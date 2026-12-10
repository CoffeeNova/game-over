using Microsoft.Extensions.Options;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public sealed class IdentityProviderOptionsTests
{
    private const string Authority = "IdentityProvider:Authority";
    private const string Audience = "IdentityProvider:Audience";
    private const string ParentClientId = "IdentityProvider:ParentClientId";

    [Test]
    public async Task Start_Fails_WhenAuthorityIsMissing() => await AssertInvalid(Authority, null, Authority);

    [Test]
    public async Task Start_Fails_WhenAudienceIsMissing() => await AssertInvalid(Audience, null, Audience);

    [Test]
    public async Task Start_Fails_WhenParentClientIdIsMissing() =>
        await AssertInvalid(ParentClientId, null, ParentClientId);

    [Test]
    public async Task Start_Fails_WhenAuthorityIsHttpOutsideDevelopment() =>
        await AssertInvalid(Authority, "http://issuer.test", Authority, "Production");

    [TestCase("https://issuer.test?query=value")]
    [TestCase("https://issuer.test#fragment")]
    [TestCase("https://user@issuer.test")]
    public async Task Start_Fails_WhenAuthorityHasQueryFragmentOrUserInfo(string value) =>
        await AssertInvalid(Authority, value, Authority);

    [Test]
    public async Task Start_Succeeds_WhenAuthorityIsHttpInTesting()
    {
        // Arrange
        await using var factory = CreateFactory(Authority, "http://issuer.test");

        // Act
        using var client = factory.CreateClient();

        // Assert
        client.ShouldNotBeNull();
    }

    private static async Task AssertInvalid(string key, string? value, string expected, string environment = "Testing")
    {
        // Arrange
        await using var factory = CreateFactory(key, value, environment);

        // Act
        Func<HttpClient> start = factory.CreateClient;

        // Assert
        start.ShouldThrow<OptionsValidationException>().Message.ShouldContain(expected);
    }

    private static GameOverFactory CreateFactory(string key, string? value, string environment = "Testing")
    {
        Dictionary<string, string?> settings = new() { [key] = value };
        return new GameOverFactory(PostgresFixture.ConnectionString, settings: settings, environmentName: environment);
    }
}
