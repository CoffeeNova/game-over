using System.Net;
using System.Text;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public sealed class ParentEndpointsTests
{
    private const string Parents = "/api/v1/parents";
    private const string Me = "/api/v1/parents/me";
    private readonly string _subject = Guid.NewGuid().ToString();
    private ParentTokenTestHost _host = null!;
    private string _token = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [SetUp]
    public async Task SetUp()
    {
        _host = await ParentTokenTestHost.Create();
        _token = _host.Issuer.Issue(_subject);
        _host.UseToken(_token);
    }

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task Post_Returns201WithLocationAndId_WhenNoAccount()
    {
        // Arrange
        _host.Issuer.EmailVerified = true;

        // Act
        using var response = await _host.Client.PostAsync(Parents, null, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Location?.ToString().ShouldBe(Me);
        var parent = await response.Content.ReadFromJsonAsync<ParentTestResponse>(Cancellation);
        parent.ShouldNotBeNull().ParentId.ShouldNotBe(Guid.Empty);
        parent.EmailVerified.ShouldBeTrue();
    }

    [Test]
    public async Task Post_Returns200WithSameId_WhenAccountExists()
    {
        // Arrange
        var first = await Create();

        // Act
        using var response = await _host.Client.PostAsync(Parents, null, Cancellation);
        var second = await response.Content.ReadFromJsonAsync<ParentTestResponse>(Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.ShouldNotBeNull().ParentId.ShouldBe(first.ParentId);
    }

    [Test]
    public async Task Post_CreatesOneAccount_WhenRacedFiveTimes()
    {
        // Arrange
        var database = new ParentDatabase(_host.Database.ConnectionString);

        // Act
        var statuses = await database.RacePosts(_host.Client, _token, 5, Cancellation);

        // Assert
        statuses.Count(status => status == HttpStatusCode.Created).ShouldBe(1);
        statuses.Count(status => status == HttpStatusCode.OK).ShouldBe(4);
        (await database.CountUsers(Cancellation)).ShouldBe(1);
        (await database.CountLogins(Cancellation)).ShouldBe(1);
    }

    [Test]
    public async Task Post_IgnoresBody_WhenBodyIsSent()
    {
        // Arrange
        using var body = new StringContent("ignored", Encoding.UTF8, "text/plain");

        // Act
        using var response = await _host.Client.PostAsync(Parents, body, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Test]
    public async Task Post_ReturnsAnotherId_WhenSubjectDiffers()
    {
        // Arrange
        var first = await Create();
        _host.UseToken(_host.Issuer.Issue(Guid.NewGuid().ToString()));

        // Act
        var second = await Create();

        // Assert
        second.ParentId.ShouldNotBe(first.ParentId);
    }

    [Test]
    public async Task GetMe_Returns404_WhenNoAccount()
    {
        // Arrange

        // Act
        using var response = await _host.Client.GetAsync(Me, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task GetMe_ReturnsAccount_WhenSameTokenPostedBefore()
    {
        // Arrange
        using var before = await _host.Client.GetAsync(Me, Cancellation);
        var parent = await Create();

        // Act
        using var response = await _host.Client.GetAsync(Me, Cancellation);
        var result = await response.Content.ReadFromJsonAsync<ParentTestResponse>(Cancellation);

        // Assert
        before.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull().ParentId.ShouldBe(parent.ParentId);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GetMe_ReturnsEmailVerified_FromUserInfo(bool verified)
    {
        // Arrange
        _host.Issuer.EmailVerified = verified;
        await Create();

        // Act
        var parent = await Get();

        // Assert
        parent.EmailVerified.ShouldBe(verified);
    }

    [Test]
    public async Task GetMe_ReturnsFalse_WhenFlagIsAbsent()
    {
        // Arrange
        _host.Issuer.EmailVerified = null;
        await Create();

        // Act
        var parent = await Get();

        // Assert
        parent.EmailVerified.ShouldBeFalse();
    }

    [Test]
    public async Task GetMe_UsesTokenClaim_WithoutUserInfoCall()
    {
        // Arrange
        _host.UseToken(_host.Issuer.Issue(_subject, shape => shape.Claims["email_verified"] = true));
        await Create();

        // Act
        var parent = await Get();

        // Assert
        parent.EmailVerified.ShouldBeTrue();
        _host.Issuer.UserInfoCalls.ShouldBe(0);
    }

    [Test]
    public async Task GetMe_UsesUserInfo_WhenTokenFlagIsNotBoolean()
    {
        // Arrange
        _host.Issuer.EmailVerified = false;
        _host.UseToken(_host.Issuer.Issue(_subject, shape => shape.Claims["email_verified"] = "true"));
        await Create();

        // Act
        var parent = await Get();

        // Assert
        parent.EmailVerified.ShouldBeFalse();
        _host.Issuer.UserInfoCalls.ShouldBe(1);
    }

    [Test]
    public async Task GetMe_CallsUserInfoOnce_WhenSameTokenIsUsedTwice()
    {
        // Arrange
        await Create();

        // Act
        await Get();
        await Get();

        // Assert
        _host.Issuer.UserInfoCalls.ShouldBe(1);
    }

    [Test]
    public async Task GetMe_CallsUserInfoOnce_WhenTokenIsExpiredWithinClockSkew()
    {
        // Arrange
        _host.UseToken(_host.Issuer.Issue(_subject, shape => shape.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-30)));

        // Act
        using var first = await _host.Client.GetAsync(Me, Cancellation);
        using var second = await _host.Client.GetAsync(Me, Cancellation);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        second.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        _host.Issuer.UserInfoCalls.ShouldBe(1);
    }

    [Test]
    public async Task GetMe_CachesUntilConfiguredSkew_WhenClockSkewIsChanged()
    {
        // Arrange
        await using var host = await ParentTokenTestHost.Create(TimeSpan.FromMinutes(2));
        host.UseToken(host.Issuer.Issue(_subject, shape => shape.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-90)));

        // Act
        using var first = await host.Client.GetAsync(Me, Cancellation);
        using var second = await host.Client.GetAsync(Me, Cancellation);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        second.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        host.Issuer.UserInfoCalls.ShouldBe(1);
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public async Task GetMe_Returns500_WhenUserInfoFails(HttpStatusCode status)
    {
        // Arrange
        _host.Issuer.UserInfoStatus = status;

        // Act
        using var response = await _host.Client.GetAsync(Me, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        _host.LogTexts().ShouldNotContain(text => text.Contains(_token, StringComparison.Ordinal));
    }

    [Test]
    public async Task Logs_ContainNoSubjectOrToken_WhenParentIsCreatedAndRead()
    {
        // Arrange
        var parent = await Create();

        // Act
        await Get();

        // Assert
        var texts = _host.LogTexts();
        texts.ShouldContain(text => text.Contains(parent.ParentId.ToString(), StringComparison.OrdinalIgnoreCase));
        texts.ShouldNotContain(text => text.Contains(_subject, StringComparison.Ordinal));
        texts.ShouldNotContain(text => text.Contains(_token, StringComparison.Ordinal));
    }

    private async Task<ParentTestResponse> Create()
    {
        using var response = await _host.Client.PostAsync(Parents, null, Cancellation);
        response.EnsureSuccessStatusCode();
        var parent = await response.Content.ReadFromJsonAsync<ParentTestResponse>(Cancellation);
        return parent.ShouldNotBeNull();
    }

    private async Task<ParentTestResponse> Get()
    {
        using var response = await _host.Client.GetAsync(Me, Cancellation);
        response.EnsureSuccessStatusCode();
        var parent = await response.Content.ReadFromJsonAsync<ParentTestResponse>(Cancellation);
        return parent.ShouldNotBeNull();
    }
}
