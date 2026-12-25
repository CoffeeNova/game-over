using System.Security.Claims;
using System.Text;
using System.Text.Json.Nodes;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

namespace GameOver.Identity.IntegrationTests.Devices;

public sealed class ZitadelDeviceTokensTests
{
    private readonly ZitadelDeviceTokens _tokens = new();

    private const string MetadataClaim = "urn:zitadel:iam:user:metadata";

    [Test]
    public void Read_ReturnsFamily_WhenTokenIsRecordedAccessToken()
    {
        // Arrange
        var claims = ZitadelV422Tokens.Claims(ZitadelV422Tokens.AccessTokenPayload);

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<DeviceTokenFamily>().FamilyId.ShouldBe(Guid.Parse(ZitadelV422Tokens.FamilyId));
    }

    [Test]
    public void Read_ReturnsForeignShape_WhenTokenIsRecordedIdToken()
    {
        // Arrange
        var claims = ZitadelV422Tokens.Claims(ZitadelV422Tokens.IdTokenPayload);

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<ForeignTokenShapeError>();
    }

    [Test]
    public void Read_ReturnsForeignShape_WhenClientIdDiffersFromSubject()
    {
        // Arrange
        var claims = Claims(payload => payload["client_id"] = "web-panel");

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<ForeignTokenShapeError>();
    }

    [Test]
    public void Read_ReturnsForeignShape_WhenClientIdIsMissing()
    {
        // Arrange
        var claims = Claims(payload => payload.Remove("client_id"));

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<ForeignTokenShapeError>();
    }

    [Test]
    public void Read_ReturnsForeignShape_WhenClientIdIsArray()
    {
        // Arrange
        var claims = Claims(payload => payload["client_id"] = new JsonArray(ZitadelV422Tokens.DeviceId, "web-panel"));

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<ForeignTokenShapeError>();
    }

    [Test]
    public void Read_ReturnsForeignShape_WhenClientIdAndSubjectAreEmpty()
    {
        // Arrange
        var claims = Claims(payload =>
        {
            payload["client_id"] = string.Empty;
            payload["sub"] = string.Empty;
        });

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<ForeignTokenShapeError>();
    }

    [TestCase(ZitadelV422Tokens.DeviceId)]
    [TestCase("web-panel")]
    public void Read_ReturnsForeignShape_WhenAzpIsPresent(string azp)
    {
        // Arrange
        var claims = Claims(payload => payload["azp"] = azp);

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<ForeignTokenShapeError>();
    }

    [Test]
    public void Read_ReturnsFamilyClaimError_WhenMetadataIsMissing()
    {
        // Arrange
        var claims = Claims(payload => payload.Remove(MetadataClaim));

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<FamilyClaimError>();
    }

    [Test]
    public void Read_ReturnsFamilyClaimError_WhenMetadataIsArrayOfSeveralEntries()
    {
        // Arrange
        // The JWT library turns each array element into its own claim, so only an array of several entries is
        // detectable (a single-entry array reads like the observed object).
        var entry = new JsonObject { ["family_id"] = ZitadelV422Tokens.FamilyIdBase64 };
        var claims = Claims(payload => payload[MetadataClaim] = new JsonArray(entry.DeepClone(), entry.DeepClone()));

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<FamilyClaimError>();
    }

    [Test]
    public void Read_ReturnsFamilyClaimError_WhenFamilyIsNotBase64()
    {
        // Arrange
        var claims = WithFamily("%%% not base64 %%%");

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<FamilyClaimError>();
    }

    [Test]
    public void Read_ReturnsFamilyClaimError_WhenFamilyIsNotGuid()
    {
        // Arrange
        var claims = WithFamily(Base64("not-a-guid"));

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<FamilyClaimError>();
    }

    [Test]
    public void Read_ReturnsFamilyClaimError_WhenFamilyIsNotDFormat()
    {
        // Arrange
        var claims = WithFamily(Base64(Guid.Parse(ZitadelV422Tokens.FamilyId).ToString("N")));

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<FamilyClaimError>();
    }

    [Test]
    public void Read_ReturnsFamilyClaimError_WhenFamilyIsTooLong()
    {
        // Arrange
        var claims = WithFamily(Base64(new string('a', 100_000)));

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<FamilyClaimError>();
    }

    [Test]
    public void Read_ReturnsFamilyClaimError_WhenFamilyKeyIsMissing()
    {
        // Arrange
        var claims = Claims(payload => payload[MetadataClaim] = new JsonObject { ["other"] = "value" });

        // Act
        var result = _tokens.Read(claims);

        // Assert
        result.Value.ShouldBeOfType<FamilyClaimError>();
    }

    private static string Base64(string value) => Convert.ToBase64String(Encoding.ASCII.GetBytes(value));

    private static IReadOnlyList<Claim> WithFamily(string family) =>
        Claims(payload => payload[MetadataClaim] = new JsonObject { ["family_id"] = family });

    private static IReadOnlyList<Claim> Claims(Action<JsonObject> edit)
    {
        var payload = JsonNode.Parse(ZitadelV422Tokens.AccessTokenPayload)!.AsObject();
        edit(payload);
        return ZitadelV422Tokens.Claims(payload.ToJsonString());
    }
}
