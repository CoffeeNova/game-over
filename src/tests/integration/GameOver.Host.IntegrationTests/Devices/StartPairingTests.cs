using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class StartPairingTests
{
    private PairingTestHost _host = null!;
    private const string DefaultNetwork = "192.0.2.10";
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp() => _host = await PairingTestHost.Create();

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PostPairingRequests_ReturnsCreated_WhenRequestIsValid()
    {
        // Arrange
        var expectedExpiry = _host.Clock.GetUtcNow().AddMinutes(10);

        // Act
        using var response = await _host.Start(DefaultNetwork);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await ReadBody(response);
        AssertCreated(body, expectedExpiry);
        response
            .Headers.Location.ShouldNotBeNull()
            .OriginalString.ShouldBe($"{PairingTestHost.Requests}/{body["pairingId"]}");
    }

    [Test]
    public async Task PostPairingRequests_ReturnsBadRequest_WhenKeyIsPrivate()
    {
        // Arrange
        using var rsa = RSA.Create(2048);

        // Act / Assert
        await RejectField("publicKey", rsa.ExportPkcs8PrivateKeyPem());
    }

    [Test]
    public async Task PostPairingRequests_ReturnsBadRequest_WhenKeyIsRsa1024()
    {
        // Arrange
        using var rsa = RSA.Create(1024);

        // Act / Assert
        await RejectField("publicKey", rsa.ExportSubjectPublicKeyInfoPem());
    }

    [Test]
    public async Task PostPairingRequests_ReturnsBadRequest_WhenKeyIsNotRsa()
    {
        // Arrange
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        // Act / Assert
        await RejectField("publicKey", key.ExportSubjectPublicKeyInfoPem());
    }

    [Test]
    public async Task PostPairingRequests_ReturnsBadRequest_WhenOsVersionHasCyrillic() =>
        await RejectField("osVersion", "Windows Ж");

    [Test]
    public async Task PostPairingRequests_ReturnsBadRequest_WhenClientVersionIsTooLong() =>
        await RejectField("clientVersion", new string('A', 51));

    [Test]
    public async Task PostPairingRequests_ReturnsBadRequest_WhenPublicKeyIsTooLong() =>
        await RejectField("publicKey", new string(' ', 2048) + _host.PublicKey);

    [Test]
    public async Task PostPairingRequests_ReturnsBadRequest_WhenOsVersionIsTooLong() =>
        await RejectField("osVersion", new string('A', 101));

    [Test]
    public async Task PostPairingRequests_ReturnsBadRequest_WhenAllFieldsAreNull()
    {
        // Arrange
        var body = new JsonObject
        {
            ["publicKey"] = null,
            ["osVersion"] = null,
            ["clientVersion"] = null,
        };

        // Act / Assert
        await AssertNoInsert(body);
    }

    [Test]
    public async Task PostPairingRequests_ReturnsPayloadTooLarge_WhenBodyExceeds8Kb()
    {
        // Arrange
        var json = _host.ValidRequest().ToJsonString();
        var oversized = json.PadRight(8193);

        // Act
        using var response = await _host.Post(
            DefaultNetwork,
            new StringContent(oversized, Encoding.UTF8, "application/json")
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Test]
    public async Task PostPairingRequests_ReturnsTooManyRequests_WhenNetworkExceedsLimit()
    {
        // Arrange
        const string Network = "192.0.2.20";
        await _host.FillStartQuota(_ => Network);

        // Act
        using var rejected = await _host.Start(Network);
        using var other = await _host.Start("192.0.2.21");

        // Assert
        AssertRateLimit(rejected);
        other.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Test]
    public async Task PostPairingRequests_SharesLimit_WhenIpv6AddressesShareSlash64()
    {
        // Arrange
        await _host.FillStartQuota(index => $"2001:db8:0:1::{index + 1:x}");

        // Act
        using var rejected = await _host.Start("2001:db8:0:1::ff");
        using var other = await _host.Start("2001:db8:0:2::ff");

        // Assert
        AssertRateLimit(rejected);
        other.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Test]
    public async Task PostPairingRequests_LogsNoSecrets_WhenRequestIsValid()
    {
        // Arrange
        const string RemoteAddress = "192.0.2.30";
        _host.ClearLogs();

        // Act
        using var response = await _host.Start(RemoteAddress);

        // Assert
        var body = await ReadBody(response);
        AssertSafeStartLog(body, RemoteAddress);
    }

    internal static async Task<JsonObject> ReadBody(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(Cancellation);
        return body.ShouldNotBeNull();
    }

    private static void AssertCreated(JsonObject body, DateTimeOffset expectedExpiry)
    {
        body["pairingId"]!.GetValue<Guid>().ShouldNotBe(Guid.Empty);
        Regex
            .IsMatch(body["userCode"]!.GetValue<string>(), "^[BCDFGHJKLMNPQRSTVWXZ]{4}-[BCDFGHJKLMNPQRSTVWXZ]{4}$")
            .ShouldBeTrue();
        body["expiresAt"]!.GetValue<DateTimeOffset>().ShouldBe(expectedExpiry);
        body["interval"]!.GetValue<int>().ShouldBe(5);
    }

    private async Task RejectField(string field, string value)
    {
        var body = _host.ValidRequest();
        body[field] = value;
        await AssertNoInsert(body);
    }

    private async Task AssertNoInsert(JsonObject body)
    {
        var before = await _host.CountPairings();
        using var response = await _host.Start(DefaultNetwork, body);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var after = await _host.CountPairings();
        after.ShouldBe(before);
    }

    private static void AssertRateLimit(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldNotBeNull().ShouldBeGreaterThan(TimeSpan.Zero);
    }

    private void AssertSafeStartLog(JsonObject body, string remoteAddress)
    {
        var logs = string.Join('\n', _host.LogTexts());
        var code = body["userCode"]!.GetValue<string>();
        string[] disallowed =
        [
            code,
            code.Replace("-", string.Empty, StringComparison.Ordinal),
            _host.PublicKey.Split('\n')[1],
            PairingTestHost.SampleOs,
            PairingTestHost.SampleVersion,
            remoteAddress,
        ];
        disallowed.Any(value => logs.Contains(value, StringComparison.Ordinal)).ShouldBeFalse();
        logs.Contains(body["pairingId"]!.GetValue<Guid>().ToString(), StringComparison.Ordinal).ShouldBeTrue();
    }
}
