using System.Net;
using System.Text.Json;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public sealed class VerifiedParentPolicyTests
{
    private const string VerifiedParentOnly = "/test/verified-parent-only";
    private const string Parents = "/api/v1/parents";

    private readonly string _subject = Guid.NewGuid().ToString();
    private ParentTokenTestHost _host = null!;

    [SetUp]
    public async Task SetUp() => _host = await ParentTokenTestHost.Create();

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task GetVerifiedParentOnly_ReturnsOk_WhenEmailIsVerified()
    {
        // Arrange
        _host.Issuer.EmailVerified = true;
        await CreateAccount();

        // Act
        using var response = await _host.Client.GetAsync(VerifiedParentOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [TestCase(false)]
    [TestCase(null)]
    public async Task GetVerifiedParentOnly_ReturnsForbiddenEmailVerificationRequired_WhenEmailIsNotVerified(
        bool? verified
    )
    {
        // Arrange
        _host.Issuer.EmailVerified = verified;
        await CreateAccount();

        // Act
        using var response = await _host.Client.GetAsync(VerifiedParentOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problemType = await ProblemType(response);
        problemType.ShouldBe("email-verification-required");
    }

    [Test]
    public async Task GetVerifiedParentOnly_ReturnsForbiddenParentAccountRequired_WhenAccountIsMissing()
    {
        // Arrange
        _host.Issuer.EmailVerified = false;
        _host.UseToken(_host.Issuer.Issue(_subject));

        // Act
        using var response = await _host.Client.GetAsync(VerifiedParentOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problemType = await ProblemType(response);
        problemType.ShouldBe("parent-account-required");
    }

    [Test]
    public async Task GetVerifiedParentOnly_ReturnsUnauthorized_WhenTokenIsMissing()
    {
        // Arrange

        // Act
        using var response = await _host.Client.GetAsync(VerifiedParentOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetVerifiedParentOnly_ReturnsUnauthorized_WhenDeviceTokenIsSent()
    {
        // Arrange
        var device = await _host.CreateDevice(Guid.NewGuid());
        _host.UseToken(device.Token);

        // Act
        using var response = await _host.Client.GetAsync(VerifiedParentOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private async Task CreateAccount()
    {
        _host.UseToken(_host.Issuer.Issue(_subject));
        using var created = await _host.Client.PostAsync(Parents, null, Cancellation);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    private static async Task<string?> ProblemType(HttpResponseMessage response)
    {
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>(Cancellation);
        return body.ShouldNotBeNull().RootElement.GetProperty("type").GetString();
    }
}
