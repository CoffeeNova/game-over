using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Login;
using GameOver.Server.E2ETests.Mail;
using GameOver.Server.E2ETests.Oidc;
using GameOver.Server.E2ETests.Settings;

namespace GameOver.Server.E2ETests.Checks;

public sealed class SecretRecordTests
{
    private const string Secret = "secret-value";

    [Test]
    public void ToString_HidesValues_WhenRecordHoldsSecrets()
    {
        // Arrange
        var client = new OidcClientCredentials("client", Secret);
        object[] records =
        [
            client,
            new E2ESettings(
                new Uri("http://localhost:8080"),
                new Uri("http://localhost:8025"),
                new Uri("http://localhost:5081"),
                "client",
                Secret,
                "project"
            ),
            new AuthorizationRequest(new Uri("http://localhost:8080"), "state", Secret, client),
            new TokenResponse(Secret, Secret),
            new SignedUpParent(Secret, Secret),
            new MailMessage("id", Secret),
            new PairingRequestResponse(Guid.NewGuid(), Secret, DateTimeOffset.UnixEpoch, 5),
            new FamilyMemberResponse(Guid.NewGuid(), "Owner", "Pat", Secret),
        ];

        // Act
        var texts = records.Select(record => record.ToString()).ToList();

        // Assert
        texts.ShouldAllBe(text => !text!.Contains(Secret));
    }
}
