using System.Net;
using System.Text.Json;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Parents;
using GameOver.Shared.Contracts.Families;

namespace GameOver.Host.IntegrationTests.Families;

[TestFixture]
public sealed class UnverifiedParentFamilyEndpointsTests
{
    private const string FamiliesPath = "/api/v1/families";
    private const string ValidTimeZone = "Europe/Berlin";

    private ParentTokenTestHost _host = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _host = await ParentTokenTestHost.Create();
        _host.Issuer.EmailVerified = false;
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PostFamilies_ReturnsForbidden_WhenEmailIsUnverified()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await PostFamily(_host, parent, "Smith", ValidTimeZone);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problemType = await ProblemType(response);
        problemType.ShouldBe("email-verification-required");
        var families = await ListFamilies(_host, parent);
        families.ShouldBeEmpty();
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static HttpRequestMessage CreateRequest(string name, string timeZone) =>
        new(HttpMethod.Post, FamiliesPath) { Content = JsonContent.Create(new CreateFamilyRequest(name, timeZone)) };

    private static Task<HttpResponseMessage> PostFamily(
        TokenTestHost host,
        TestParent parent,
        string name,
        string timeZone
    ) => host.Send(CreateRequest(name, timeZone), parent.Token);

    private static async Task<IReadOnlyList<FamilySummaryResponse>> ListFamilies(TokenTestHost host, TestParent parent)
    {
        using var response = await host.Send(new HttpRequestMessage(HttpMethod.Get, FamiliesPath), parent.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var list = await response.Content.ReadFromJsonAsync<List<FamilySummaryResponse>>(Cancellation);
        return list.ShouldNotBeNull();
    }

    private static async Task<string?> ProblemType(HttpResponseMessage response)
    {
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>(Cancellation);
        return body.ShouldNotBeNull().RootElement.GetProperty("type").GetString();
    }
}
