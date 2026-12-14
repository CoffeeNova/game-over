using System.Net;
using System.Text.Json;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Parents;
using GameOver.Shared.Contracts.Families;

namespace GameOver.Host.IntegrationTests.Families;

[TestFixture]
public sealed class FamilyEndpointsTests
{
    private const string FamiliesPath = "/api/v1/families";
    private const string ParentLogin = "ownerlogin";
    private const string ParentEmail = "owner.mail@example.com";
    private const string ValidTimeZone = "Europe/Berlin";

    private ParentTokenTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _host = await ParentTokenTestHost.Create();
        UseVerifiedProfile(_host);
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PostFamilies_ReturnsCreatedWithOwner_WhenParentIsVerified()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await PostFamily(_host, parent, "Smith", ValidTimeZone);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var family = await ReadFamily(response);
        response.Headers.Location.ShouldNotBeNull().ToString().ShouldBe($"{FamiliesPath}/{family.Id}");
        family.Name.ShouldBe("Smith");
        family.TimeZone.ShouldBe(ValidTimeZone);
        family.Children.ShouldBeEmpty();
        var member = family.Members.ShouldHaveSingleItem();
        member.ParentId.ShouldBe(parent.ParentId);
        member.Role.ShouldBe("Owner");
        member.Login.ShouldBe(ParentLogin);
        member.Email.ShouldBe(ParentEmail);
    }

    [Test]
    public async Task PostFamilies_StoresTrimmedName_WhenNameIsPadded()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await PostFamily(_host, parent, " Smith ", ValidTimeZone);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var family = await ReadFamily(response);
        family.Name.ShouldBe("Smith");
    }

    [Test]
    public async Task PostFamilies_StoresCanonicalTimeZone_WhenTimeZoneIsLowercase()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await PostFamily(_host, parent, "Smith", "europe/berlin");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var family = await ReadFamily(response);
        family.TimeZone.ShouldBe(ValidTimeZone);
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("012345678901234567890123456789012345678901234567890123456789X")]
    public async Task PostFamilies_ReturnsBadRequest_WhenNameIsInvalid(string name)
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await PostFamily(_host, parent, name, ValidTimeZone);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var families = await ListFamilies(_host, parent);
        families.ShouldBeEmpty();
    }

    [TestCase("Not/AZone")]
    [TestCase("Pacific Standard Time")]
    [TestCase("Europe/0123456789012345678901234567890123456789012345678901234567890")]
    public async Task PostFamilies_ReturnsBadRequest_WhenTimeZoneIsInvalid(string timeZone)
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await PostFamily(_host, parent, "Smith", timeZone);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var families = await ListFamilies(_host, parent);
        families.ShouldBeEmpty();
    }

    [Test]
    public async Task PostFamilies_ReturnsConflict_WhenParentAlreadyHasFamily()
    {
        // Arrange
        var parent = await _host.CreateParent();
        using var first = await PostFamily(_host, parent, "Smith", ValidTimeZone);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Act
        using var response = await PostFamily(_host, parent, "Jones", ValidTimeZone);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var families = await ListFamilies(_host, parent);
        families.ShouldHaveSingleItem().Name.ShouldBe("Smith");
    }

    [Test]
    public async Task PostFamilies_CreatesOneFamily_WhenRequestsRace()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        var responses = await Task.WhenAll(
            PostFamily(_host, parent, "Smith", ValidTimeZone),
            PostFamily(_host, parent, "Smith", ValidTimeZone)
        );

        // Assert
        try
        {
            responses
                .Select(response => response.StatusCode)
                .Order()
                .ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict]);
            var families = await ListFamilies(_host, parent);
            families.ShouldHaveSingleItem();
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    [Test]
    public async Task PostFamilies_ReturnsUnauthorized_WhenDeviceTokenIsSent()
    {
        // Arrange
        var device = await _host.CreateDevice(Guid.NewGuid());

        // Act
        using var response = await _host.Send(CreateRequest("Smith", ValidTimeZone), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PostFamilies_ReturnsForbiddenParentAccountRequired_WhenAccountIsMissing()
    {
        // Arrange
        var token = _host.Issuer.Issue(Guid.NewGuid().ToString());

        // Act
        using var response = await _host.Send(CreateRequest("Smith", ValidTimeZone), token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problemType = await ProblemType(response);
        problemType.ShouldBe("parent-account-required");
    }

    [Test]
    public async Task PostFamilies_ReturnsUnauthorized_WhenTokenIsMissing()
    {
        // Arrange

        // Act
        using var response = await _host.Client.SendAsync(CreateRequest("Smith", ValidTimeZone), Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PostFamilies_LogsNoNameLoginOrEmail_WhenFamilyIsCreated()
    {
        // Arrange
        var parent = await _host.CreateParent();
        const string Name = "Zxqvuniquefamilyname";
        _host.ClearLogs();

        // Act
        using var response = await PostFamily(_host, parent, Name, ValidTimeZone);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var family = await ReadFamily(response);
        var texts = _host.LogTexts();
        texts.ShouldContain(text => text.Contains(family.Id.ToString("D"), StringComparison.Ordinal));
        texts.ShouldNotContain(text => text.Contains(Name, StringComparison.OrdinalIgnoreCase));
        texts.ShouldNotContain(text => text.Contains(ParentLogin, StringComparison.OrdinalIgnoreCase));
        texts.ShouldNotContain(text => text.Contains(ParentEmail, StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task GetFamilies_ReturnsOwnFamilyWithRole_WhenParentIsOwner()
    {
        // Arrange
        var parent = await _host.CreateParent();
        using var created = await PostFamily(_host, parent, "Smith", ValidTimeZone);
        var family = await ReadFamily(created);

        // Act
        var summaries = await ListFamilies(_host, parent);

        // Assert
        var summary = summaries.ShouldHaveSingleItem();
        summary.Id.ShouldBe(family.Id);
        summary.Name.ShouldBe("Smith");
        summary.Role.ShouldBe("Owner");
    }

    [Test]
    public async Task GetFamilies_ReturnsEmpty_WhenParentHasNoFamily()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        var summaries = await ListFamilies(_host, parent);

        // Assert
        summaries.ShouldBeEmpty();
    }

    [Test]
    public async Task GetFamilies_ReturnsNoOtherFamily_WhenParentIsMemberOfAnother()
    {
        // Arrange
        var owner = await _host.CreateParent();
        using var created = await PostFamily(_host, owner, "Smith", ValidTimeZone);
        var family = await ReadFamily(created);

        // Act
        // Assert
        await _host.AssertOtherFamilyParentSeesNone(
            () => new HttpRequestMessage(HttpMethod.Get, FamiliesPath),
            [family.Id]
        );
    }

    [Test]
    public async Task GetFamilies_ReturnsUnauthorized_WhenDeviceTokenIsSent()
    {
        // Arrange
        var device = await _host.CreateDevice(Guid.NewGuid());

        // Act
        using var response = await _host.Send(new HttpRequestMessage(HttpMethod.Get, FamiliesPath), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetFamilies_ReturnsUnauthorized_WhenTokenIsMissing()
    {
        // Arrange

        // Act
        using var response = await _host.Client.GetAsync(FamiliesPath, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetFamily_ReturnsMembersWithLoginAndEmail_WhenCallerIsMember()
    {
        // Arrange
        var parent = await _host.CreateParent();
        using var created = await PostFamily(_host, parent, "Smith", ValidTimeZone);
        var family = await ReadFamily(created);

        // Act
        using var response = await _host.Send(GetRequest(family.Id), parent.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await ReadFamily(response);
        body.Id.ShouldBe(family.Id);
        body.Children.ShouldBeEmpty();
        var member = body.Members.ShouldHaveSingleItem();
        member.ParentId.ShouldBe(parent.ParentId);
        member.Role.ShouldBe("Owner");
        member.Login.ShouldBe(ParentLogin);
        member.Email.ShouldBe(ParentEmail);
    }

    [Test]
    public async Task GetFamily_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var owner = await _host.CreateParent();
        using var created = await PostFamily(_host, owner, "Smith", ValidTimeZone);
        var family = await ReadFamily(created);

        // Act
        // Assert
        await _host.AssertNotFoundForOtherFamilyParent(() => GetRequest(family.Id));
    }

    [Test]
    public async Task GetFamily_ReturnsNotFound_WhenFamilyIsUnknown()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await _host.Send(GetRequest(Guid.NewGuid()), parent.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task GetFamily_ReturnsUnauthorized_WhenDeviceTokenOfSameFamilyIsSent()
    {
        // Arrange
        var owner = await _host.CreateParent();
        using var created = await PostFamily(_host, owner, "Smith", ValidTimeZone);
        var family = await ReadFamily(created);
        var device = await _host.CreateDevice(family.Id);

        // Act
        using var response = await _host.Send(GetRequest(family.Id), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetFamily_ReturnsUnauthorized_WhenDeviceTokenOfOtherFamilyIsSent()
    {
        // Arrange
        var owner = await _host.CreateParent();
        using var created = await PostFamily(_host, owner, "Smith", ValidTimeZone);
        var family = await ReadFamily(created);
        var device = await _host.CreateDevice(Guid.NewGuid());

        // Act
        // The endpoint is parent-only: a device token is not authenticated, so CrossFamily's 404 check does not apply.
        using var response = await _host.Send(GetRequest(family.Id), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static void UseVerifiedProfile(TokenTestHost host)
    {
        host.Issuer.EmailVerified = true;
        host.Issuer.Email = ParentEmail;
        host.Issuer.GivenName = ParentLogin;
    }

    private static HttpRequestMessage CreateRequest(string name, string timeZone) =>
        new(HttpMethod.Post, FamiliesPath) { Content = JsonContent.Create(new CreateFamilyRequest(name, timeZone)) };

    private static HttpRequestMessage GetRequest(Guid familyId) => new(HttpMethod.Get, $"{FamiliesPath}/{familyId}");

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

    private static async Task<FamilyResponse> ReadFamily(HttpResponseMessage response)
    {
        var family = await response.Content.ReadFromJsonAsync<FamilyResponse>(Cancellation);
        return family.ShouldNotBeNull();
    }

    private static async Task<string?> ProblemType(HttpResponseMessage response)
    {
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>(Cancellation);
        return body.ShouldNotBeNull().RootElement.GetProperty("type").GetString();
    }
}
