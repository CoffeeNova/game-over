using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameOver.Server.E2ETests.Devices;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed class DeviceIdentityTests : ApiTest
{
    private FamilyOwner? _owner;

    private FamilyOwner Owner => _owner ?? throw new InvalidOperationException("The family is not set up.");

    [OneTimeSetUp]
    public async Task SetUpFamily()
    {
        _owner = await NewOwner(TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task SRV_DID_01_PostToken_ReturnsDeviceToken_WhenAssertionIsSignedByPairedKey()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await Pair(Owner, "Laptop", cancellationToken);

        // Act
        var reply = await paired.Pc.RequestTokenWhenReady(paired.Identity, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        reply.FieldNames.ShouldContain("access_token");
        reply.FieldNames.ShouldNotContain("refresh_token");
        var claims = AccessTokenClaims.Read(reply.AccessToken!);
        claims.GetProperty("sub").GetString().ShouldBe(paired.Identity.Subject);
        AccessTokenClaims.ReadAudiences(reply.AccessToken!).ShouldContain(E2EStack.Settings.ProjectId);
        var metadata = claims.GetProperty("urn:zitadel:iam:user:metadata");
        metadata.ValueKind.ShouldBe(JsonValueKind.Object);
        var familyId = Convert.ToBase64String(Encoding.UTF8.GetBytes(Owner.FamilyId.ToString()));
        metadata.GetProperty("family_id").GetString().ShouldBe(familyId);
    }

    [Test]
    public async Task SRV_DID_02_PostToken_ReturnsNoToken_WhenAssertionIsSignedByAnotherKey()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await Pair(Owner, "Laptop", cancellationToken);
        var own = await paired.Pc.RequestTokenWhenReady(paired.Identity, cancellationToken);
        own.Status.ShouldBe(HttpStatusCode.OK);
        using var otherKey = RSA.Create(2048);

        // Act
        var reply = await paired.Pc.RequestToken(paired.Identity, otherKey, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.BadRequest);
        reply.FieldNames.ShouldNotContain("access_token");
    }
}
