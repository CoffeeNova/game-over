using System.Net;
using System.Text.Json;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public sealed class ParentAuthorizationTests
{
    private const string ParentOnly = "/test/parent-only";
    private const string Parents = "/api/v1/parents";

    private readonly string _subject = Guid.NewGuid().ToString();
    private ParentTokenTestHost _host = null!;

    [SetUp]
    public async Task SetUp() => _host = await ParentTokenTestHost.Create();

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task ParentOnly_Returns403WithProblemType_WhenNoAccount()
    {
        // Arrange
        _host.UseToken(_host.Issuer.Issue(_subject));

        // Act
        using var response = await _host.Client.GetAsync(ParentOnly, Cancellation);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>(Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        body.ShouldNotBeNull().RootElement.GetProperty("type").GetString().ShouldBe("parent-account-required");
    }

    [Test]
    public async Task ParentOnly_Returns200_WhenAccountExists()
    {
        // Arrange
        _host.UseToken(_host.Issuer.Issue(_subject));
        using var created = await _host.Client.PostAsync(Parents, null, Cancellation);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Act
        using var response = await _host.Client.GetAsync(ParentOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task ParentOnly_Returns401_WhenNoToken()
    {
        // Arrange

        // Act
        using var response = await _host.Client.GetAsync(ParentOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [TestCase("gameover_parent_id")]
    [TestCase("GAMEOVER_PARENT_ID")]
    public async Task ParentOnly_Returns403_WhenTokenContainsForgedParentId(string claimType)
    {
        // Arrange
        _host.UseToken(_host.Issuer.Issue(_subject, shape => shape.Claims[claimType] = Guid.NewGuid().ToString()));

        // Act
        using var response = await _host.Client.GetAsync(ParentOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task GetMe_IgnoresForgedInternalClaims_WhenAccountExists()
    {
        // Arrange
        _host.UseToken(_host.Issuer.Issue(_subject, shape =>
            {
                shape.Claims["gameover_parent_id"] = Guid.NewGuid().ToString();
                shape.Claims["gameover_email_verified"] = true;
                shape.Claims["email_verified"] = false;
            }));
        using var created = await _host.Client.PostAsync(Parents, null, Cancellation);
        var actual = await created.Content.ReadFromJsonAsync<ParentTestResponse>(Cancellation);

        // Act
        using var response = await _host.Client.GetAsync("/api/v1/parents/me", Cancellation);
        var result = await response.Content.ReadFromJsonAsync<ParentTestResponse>(Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull().ParentId.ShouldBe(actual.ShouldNotBeNull().ParentId);
        result.EmailVerified.ShouldBeFalse();
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;
}
