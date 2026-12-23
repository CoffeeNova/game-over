using Microsoft.Extensions.Configuration;

namespace GameOver.Server.E2ETests.Settings;

public sealed class E2ESettingsTests
{
    [Test]
    public void Read_ReturnsDefaults_WhenOnlyClientSettingsAreSet()
    {
        // Arrange
        var configuration = Configuration(ClientSettings());

        // Act
        var settings = E2ESettings.Read(configuration);

        // Assert
        settings.Authority.ShouldBe(new Uri("http://localhost:8080/"));
        settings.MailpitBaseUrl.ShouldBe(new Uri("http://localhost:8025/"));
        settings.ApiBaseUrl.ShouldBe(new Uri("http://localhost:5081/"));
    }

    [Test]
    public void FindMissingKeys_ReturnsClientSecret_WhenClientSecretIsMissing()
    {
        // Arrange
        var values = ClientSettings();
        values.Remove("Oidc:ClientSecret");

        // Act
        var missing = E2ESettings.FindMissingKeys(Configuration(values));

        // Assert
        missing.ShouldBe(["Oidc:ClientSecret"]);
    }

    [Test]
    public void FindMissingKeys_ReturnsAllClientKeys_WhenNothingIsSet()
    {
        // Arrange
        var configuration = Configuration([]);

        // Act
        var missing = E2ESettings.FindMissingKeys(configuration);

        // Assert
        missing.ShouldBe(["Oidc:ClientId", "Oidc:ClientSecret", "Oidc:Audience"]);
    }

    [Test]
    public void FindMissingKeys_ReturnsEmpty_WhenClientSettingsAreSet()
    {
        // Arrange
        var configuration = Configuration(ClientSettings());

        // Act
        var missing = E2ESettings.FindMissingKeys(configuration);

        // Assert
        missing.ShouldBeEmpty();
    }

    [Test]
    public void Read_Throws_WhenClientIdIsMissing()
    {
        // Arrange
        var values = ClientSettings();
        values.Remove("Oidc:ClientId");
        var configuration = Configuration(values);

        // Act
        var error = Should.Throw<InvalidOperationException>(() => E2ESettings.Read(configuration));

        // Assert
        error.Message.ShouldContain("Oidc:ClientId");
    }

    [Test]
    public void Read_UsesOverrides_WhenAddressesAreSet()
    {
        // Arrange
        var values = ClientSettings();
        values["E2E:IdentityProvider:Authority"] = "http://localhost:9080";
        values["E2E:Mailpit:BaseUrl"] = "http://localhost:9025";
        values["E2E:Api:BaseUrl"] = "http://localhost:9081";

        // Act
        var settings = E2ESettings.Read(Configuration(values));

        // Assert
        settings.Authority.ShouldBe(new Uri("http://localhost:9080/"));
        settings.MailpitBaseUrl.ShouldBe(new Uri("http://localhost:9025/"));
        settings.ApiBaseUrl.ShouldBe(new Uri("http://localhost:9081/"));
    }

    [TestCase("http://localhost:5090/signin-oidc?code=x", true)]
    [TestCase("http://localhost:5090", false)]
    [TestCase("http://localhost:50901/signin-oidc", false)]
    [TestCase("http://localhost:8080/oauth/v2/authorize", false)]
    public void IsClientUrl_ReturnsExpected_WhenUrlIsGiven(string url, bool expected)
    {
        // Act
        var result = E2ESettings.IsClientUrl(url);

        // Assert
        result.ShouldBe(expected);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static Dictionary<string, string?> ClientSettings() =>
        new()
        {
            ["Oidc:ClientId"] = "client",
            ["Oidc:ClientSecret"] = "secret",
            ["Oidc:Audience"] = "project",
        };
}
