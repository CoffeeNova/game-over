using System.Net;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public sealed class ParentLoginTests
{
    private string _subject = null!;
    private ParentTokenTestHost _host = null!;

    private const string Parents = "/api/v1/parents";
    private const string Me = "/api/v1/parents/me";

    [OneTimeSetUp]
    public async Task OneTimeSetUp() => _host = await ParentTokenTestHost.Create();

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _host.DisposeAsync();

    [SetUp]
    public void SetUp()
    {
        _subject = Guid.NewGuid().ToString();
        _host.Issuer.GivenName = null;
        UseFreshToken();
    }

    [Test]
    public async Task PostParents_StoresUserInfoGivenName_WhenTokenHasNone()
    {
        // Arrange
        _host.Issuer.GivenName = "Pat";
        var callsBefore = _host.Issuer.UserInfoCalls;

        // Act
        await Create();

        // Assert
        var login = await Database.Login(_subject, Cancellation);
        login.ShouldBe("Pat");
        (_host.Issuer.UserInfoCalls - callsBefore).ShouldBe(1);
    }

    [Test]
    public async Task PostParents_StoresTokenGivenName_WhenTokenCarriesIt()
    {
        // Arrange
        _host.Issuer.GivenName = "Pat";
        _host.UseToken(_host.Issuer.Issue(_subject, shape => shape.Claims["given_name"] = "Tok"));

        // Act
        await Create();

        // Assert
        var login = await Database.Login(_subject, Cancellation);
        login.ShouldBe("Tok");
    }

    [Test]
    public async Task PostParents_StoresNoLoginWithoutUserInfoCall_WhenTokenAnswersEmailAlone()
    {
        // Arrange
        _host.Issuer.GivenName = "Pat";
        _host.UseToken(_host.Issuer.Issue(_subject, shape =>
            {
                shape.Claims["email"] = "token@example.com";
                shape.Claims["email_verified"] = true;
            }));
        var callsBefore = _host.Issuer.UserInfoCalls;

        // Act
        await Create();

        // Assert
        var login = await Database.Login(_subject, Cancellation);
        login.ShouldBeNull();
        _host.Issuer.UserInfoCalls.ShouldBe(callsBefore);
    }

    [Test]
    public async Task PostParents_UpdatesLogin_WhenGivenNameChanged()
    {
        // Arrange
        _host.Issuer.GivenName = "Pat";
        await Create();
        _host.Issuer.GivenName = "Sam";
        UseFreshToken();

        // Act
        using var response = await _host.Client.PostAsync(Parents, null, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var login = await Database.Login(_subject, Cancellation);
        login.ShouldBe("Sam");
    }

    [Test]
    public async Task PostParents_KeepsLogin_WhenGivenNameIsMissing()
    {
        // Arrange
        _host.Issuer.GivenName = "Pat";
        await Create();
        _host.Issuer.GivenName = null;
        UseFreshToken();

        // Act
        await Create();

        // Assert
        var login = await Database.Login(_subject, Cancellation);
        login.ShouldBe("Pat");
    }

    [Test]
    public async Task PostParents_StoresNoLogin_WhenUserInfoGivenNameIsNotAString()
    {
        // Arrange
        _host.Issuer.GivenName = 42;

        // Act
        using var response = await _host.Client.PostAsync(Parents, null, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var login = await Database.Login(_subject, Cancellation);
        login.ShouldBeNull();
    }

    [Test]
    public async Task PostParents_UsesUserInfoGivenName_WhenTokenGivenNameIsNotAString()
    {
        // Arrange
        _host.Issuer.GivenName = "Pat";
        _host.UseToken(_host.Issuer.Issue(_subject, shape => shape.Claims["given_name"] = 42));

        // Act
        await Create();

        // Assert
        var login = await Database.Login(_subject, Cancellation);
        login.ShouldBe("Pat");
    }

    [Test]
    public async Task PostParents_UsesUserInfoGivenName_WhenTokenGivenNameIsAnArray()
    {
        // Arrange
        _host.Issuer.GivenName = "Pat";
        _host.UseToken(
            _host.Issuer.Issue(_subject, shape => shape.Claims["given_name"] = new List<string> { "A", "B" })
        );

        // Act
        await Create();

        // Assert
        var login = await Database.Login(_subject, Cancellation);
        login.ShouldBe("Pat");
    }

    [Test]
    public async Task PostParents_IgnoresInternalGivenNameClaim_WhenTokenCarriesIt()
    {
        // Arrange
        _host.Issuer.GivenName = "Pat";
        _host.UseToken(_host.Issuer.Issue(_subject, shape => shape.Claims["gameover_given_name"] = "Forged"));

        // Act
        await Create();

        // Assert
        var login = await Database.Login(_subject, Cancellation);
        login.ShouldBe("Pat");
    }

    [Test]
    public async Task PostParents_LogsNoLogin_WhenLoginIsStoredAndUpdated()
    {
        // Arrange
        _host.Issuer.GivenName = "Patlogin";
        await Create();
        _host.Issuer.GivenName = "Samlogin";
        UseFreshToken();

        // Act
        await Create();

        // Assert
        var texts = _host.LogTexts();
        texts.ShouldNotContain(text => text.Contains("Patlogin", StringComparison.OrdinalIgnoreCase));
        texts.ShouldNotContain(text => text.Contains("Samlogin", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task PostParents_ReturnsLogin_WhenCreated()
    {
        // Arrange
        _host.Issuer.GivenName = "Pat";

        // Act
        using var response = await _host.Client.PostAsync(Parents, null, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var parent = await response.Content.ReadFromJsonAsync<ParentTestResponse>(Cancellation);
        parent.ShouldNotBeNull().Login.ShouldBe("Pat");
    }

    [Test]
    public async Task GetParentsMe_ReturnsStoredLogin_WhenTokenHasNoGivenName()
    {
        // Arrange
        _host.Issuer.GivenName = "Pat";
        await Create();
        _host.Issuer.GivenName = null;
        UseFreshToken();

        // Act
        var parent = await _host.Client.GetFromJsonAsync<ParentTestResponse>(Me, Cancellation);

        // Assert
        parent.ShouldNotBeNull().Login.ShouldBe("Pat");
    }

    [Test]
    public async Task GetParentsMe_ReturnsNullLogin_WhenNoneIsKnown()
    {
        // Arrange
        await Create();

        // Act
        var parent = await _host.Client.GetFromJsonAsync<ParentTestResponse>(Me, Cancellation);

        // Assert
        parent.ShouldNotBeNull().Login.ShouldBeNull();
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private ParentDatabase Database => new(_host.Database.ConnectionString);

    // A new jti makes a new token even within the same second, so the cached userinfo of the old one is not reused.
    private void UseFreshToken() =>
        _host.UseToken(_host.Issuer.Issue(_subject, shape => shape.Claims["jti"] = Guid.NewGuid().ToString()));

    private async Task Create()
    {
        using var response = await _host.Client.PostAsync(Parents, null, Cancellation);
        response.EnsureSuccessStatusCode();
    }
}
