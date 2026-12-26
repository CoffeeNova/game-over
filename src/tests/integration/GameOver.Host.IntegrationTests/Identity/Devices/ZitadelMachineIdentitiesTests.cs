using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameOver.BuildingBlocks.Infrastructure.Http;
using GameOver.Host.IntegrationTests.Identity.Parents;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Devices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

public sealed class ZitadelMachineIdentitiesTests
{
    private const string KeySetting = "IdentityProvider:Management:ServiceAccountKey";

    private readonly Guid _deviceId = Guid.NewGuid();
    private readonly Guid _familyId = Guid.NewGuid();
    private RSA _serviceKey = null!;
    private ZitadelFake _zitadel = null!;
    private GameOverFactory _factory = null!;
    private IMachineIdentities _identities = null!;

    [SetUp]
    public void SetUp()
    {
        _serviceKey = RSA.Create(2048);
        _zitadel = new ZitadelFake();
        _factory = new GameOverFactory(
            PostgresFixture.ConnectionString,
            services =>
            {
                services.UseIdentityProviderHandler(() => _zitadel);
                services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging());
            },
            settings: new Dictionary<string, string?> { [KeySetting] = ServiceKeyJson() }
        );
        _identities = _factory.Services.GetRequiredService<IMachineIdentities>();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _factory.DisposeAsync();
        _zitadel.Dispose();
        _serviceKey.Dispose();
    }

    [Test]
    public async Task FindMachineUser_ThrowsMachineIdentityProviderException_WhenProviderFails()
    {
        // Arrange
        _zitadel.FailUserRequests = true;

        // Act
        var error = await Should.ThrowAsync<MachineIdentityProviderException>(() =>
            _identities.FindMachineUser(_deviceId, Cancellation)
        );

        // Assert
        error.InnerException.ShouldBeOfType<ExternalApiException>();
    }

    [Test]
    public async Task CreateMachineUser_CreatesUserWithDeviceIdAndFamilyMetadata_WhenUserIsNew()
    {
        // Act
        var subject = await _identities.CreateMachineUser(_deviceId, _familyId, Cancellation);

        // Assert
        subject.ShouldBe(Subject);
        var body = _zitadel.Body(HttpMethod.Post, "/v2/users/new");
        body["organizationId"]!.GetValue<string>().ShouldBe(ZitadelFake.OrganizationId);
        body["userId"]!.GetValue<string>().ShouldBe(Subject);
        body["username"]!.GetValue<string>().ShouldBe(Subject);
        body["machine"]!["name"]!.GetValue<string>().ShouldBe("Game Over device");
        body["machine"]!["accessTokenType"]!.GetValue<string>().ShouldBe("ACCESS_TOKEN_TYPE_JWT");
        AssertFamilyMetadata(body["metadata"]!);
        _zitadel
            .Requests.Where(request => request.Path != "/oauth/v2/token")
            .ShouldAllBe(request => request.Authorization == $"Bearer {ZitadelFake.AccessToken}");
    }

    [Test]
    public async Task CreateMachineUser_SetsFamilyMetadata_WhenUserAlreadyExists()
    {
        // Arrange
        _zitadel.Users[Subject] = ZitadelFake.Active;

        // Act
        var subject = await _identities.CreateMachineUser(_deviceId, _familyId, Cancellation);

        // Assert
        subject.ShouldBe(Subject);
        AssertFamilyMetadata(_zitadel.Body(HttpMethod.Post, $"/v2/users/{Subject}/metadata")["metadata"]!);
    }

    [Test]
    public async Task CreateMachineUser_ReadsOrganizationOnce_WhenCalledTwice()
    {
        // Act
        await _identities.CreateMachineUser(_deviceId, _familyId, Cancellation);
        await _identities.CreateMachineUser(Guid.NewGuid(), _familyId, Cancellation);

        // Assert
        _zitadel.Requests.Count(request => request.Path == "/management/v1/orgs/me").ShouldBe(1);
    }

    [TestCase(null, null)]
    [TestCase(ZitadelFake.Active, true)]
    [TestCase(ZitadelFake.Inactive, false)]
    public async Task FindMachineUser_ReturnsUserState_WhenLookedUpByDeviceId(string? state, bool? active)
    {
        // Arrange
        if (state is not null)
            _zitadel.Users[Subject] = state;

        // Act
        var user = await _identities.FindMachineUser(_deviceId, Cancellation);

        // Assert
        user?.IsActive.ShouldBe(active!.Value);
        (user is null).ShouldBe(active is null);
        user?.Subject.ShouldBe(Subject);
    }

    [Test]
    public async Task ReplaceKey_RemovesOldKeysAndAddsPublicKey_WhenUserHasKeys()
    {
        // Arrange
        _zitadel.Users[Subject] = ZitadelFake.Active;
        _zitadel.Keys.AddRange(["old-1", "old-2"]);
        using var rsa = RSA.Create(2048);
        var key = (DevicePublicKey)DevicePublicKey.Parse(rsa.ExportSubjectPublicKeyInfoPem()).Value!;

        // Act
        var keyId = await _identities.ReplaceKey(Subject, key, Cancellation);

        // Assert
        keyId.ShouldBe(ZitadelFake.NewKeyId);
        _zitadel
            .Path(HttpMethod.Delete)
            .ShouldBe([$"/v2/users/{Subject}/keys/old-1", $"/v2/users/{Subject}/keys/old-2"]);
        var search = _zitadel.Body(HttpMethod.Post, "/v2/users/keys/search");
        search["filters"]![0]!["userIdFilter"]!["id"]!.GetValue<string>().ShouldBe(Subject);
        var added = _zitadel.Body(HttpMethod.Post, $"/v2/users/{Subject}/keys");
        Encoding.ASCII.GetString(Convert.FromBase64String(added["publicKey"]!.GetValue<string>())).ShouldBe(key.Pem);
        added["expirationDate"]!.GetValue<DateTimeOffset>().ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddYears(50));
        AssertLogsOmit(key.Pem, Convert.ToBase64String(Encoding.ASCII.GetBytes(key.Pem)));
    }

    [Test]
    public async Task Deactivate_DeactivatesUser_WhenUserIsActive()
    {
        // Arrange
        _zitadel.Users[Subject] = ZitadelFake.Active;

        // Act
        await _identities.Deactivate(Subject, Cancellation);

        // Assert
        _zitadel.Users[Subject].ShouldBe(ZitadelFake.Inactive);
    }

    [TestCase(ZitadelFake.Inactive)]
    [TestCase(null)]
    public async Task Deactivate_Succeeds_WhenUserIsInactiveOrMissing(string? state)
    {
        // Arrange
        if (state is not null)
            _zitadel.Users[Subject] = state;

        // Act
        await _identities.Deactivate(Subject, Cancellation);

        // Assert
        _zitadel.Path(HttpMethod.Post).ShouldContain($"/v2/users/{Subject}/deactivate");
    }

    [Test]
    public async Task Deactivate_Throws_WhenProviderRefusesActiveUser()
    {
        // Arrange
        _zitadel.Users[Subject] = ZitadelFake.Active;
        _zitadel.RefuseDeactivation = true;

        // Act
        var error = await Should.ThrowAsync<MachineIdentityProviderException>(() =>
            _identities.Deactivate(Subject, Cancellation)
        );

        // Assert
        error.Message.ShouldNotContain(Subject);
    }

    [Test]
    public async Task GetSignIn_ReturnsDiscoveryTokenEndpointAndProjectScopes_WhenProviderIsConfigured()
    {
        // Act
        var signIn = await _identities.GetSignIn(Cancellation);

        // Assert
        signIn.TokenEndpoint.ShouldBe(new Uri($"{TestIssuer.Authority}/oauth/v2/token"));
        signIn.AssertionAudience.ShouldBe(TestIssuer.Authority);
        signIn.Scopes.ShouldBe([
            "openid",
            $"urn:zitadel:iam:org:project:id:{TestIssuer.Audience}:aud",
            "urn:zitadel:iam:user:metadata",
        ]);
    }

    [Test]
    public async Task Operations_LogNoFamilyOrToken_WhenMachineUserIsCreated()
    {
        // Act
        await _identities.CreateMachineUser(_deviceId, _familyId, Cancellation);

        // Assert
        AssertLogsOmit(_familyId.ToString(), ZitadelFake.AccessToken, _serviceKey.ExportPkcs8PrivateKeyPem());
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private string Subject => _deviceId.ToString("D");

    private void AssertFamilyMetadata(JsonNode metadata)
    {
        var entry = metadata.AsArray().ShouldHaveSingleItem()!;
        entry["key"]!.GetValue<string>().ShouldBe("family_id");
        var value = Encoding.ASCII.GetString(Convert.FromBase64String(entry["value"]!.GetValue<string>()));
        value.ShouldBe(_familyId.ToString("D"));
    }

    private void AssertLogsOmit(params string[] secrets)
    {
        var texts = _factory
            .Services.GetRequiredService<FakeLogCollector>()
            .GetSnapshot()
            .SelectMany(LogCapture.Texts)
            .ToArray();
        foreach (var secret in secrets)
            texts.ShouldNotContain(text => text.Contains(secret, StringComparison.Ordinal));
    }

    private string ServiceKeyJson() =>
        JsonSerializer.Serialize(
            new
            {
                keyId = "service-key",
                key = _serviceKey.ExportPkcs8PrivateKeyPem(),
                userId = "service-user",
            }
        );
}
