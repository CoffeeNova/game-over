using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OpenIddictSpike.Server;

namespace OpenIddictSpike.FlowTests;

public sealed class AuthorizationCodeFlowTests
{
    private SpikeFactory _factory = null!;

    [SetUp]
    public void CreateServer() => _factory = new SpikeFactory(PostgresFixture.NewDatabase());

    [TearDown]
    public async Task DisposeServer() => await _factory.DisposeAsync();

    [Test]
    public async Task CodeWithPkce_IssuesParentTokens_WhenParentSignsIn()
    {
        // Arrange
        using var browser = _factory.CreateBrowser();
        var (verifier, challenge) = Flows.Pkce();

        // Act
        var code = await Flows.AuthorizeCode(browser, challenge);
        var tokens = await Flows.RedeemCode(browser, code, verifier);

        // Assert
        tokens.Error.ShouldBeNull(tokens.ErrorDescription);
        tokens.AccessToken.ShouldNotBeNullOrEmpty();
        tokens.IdToken.ShouldNotBeNullOrEmpty();
        tokens.RefreshToken.ShouldNotBeNullOrEmpty();
        tokens.ExpiresIn.ShouldNotBeNull().ShouldBeInRange(890, 900);

        var me = await Flows.Me(browser, tokens.AccessToken);
        me.Kind.ShouldBe("parent");
        me.Subject.ShouldBe(await ParentId());
        me.FamilyId.ShouldBe(SpikeClients.SeededFamilyId.ToString());
        me.ClientId.ShouldBe(SpikeClients.WebPanel);
        me.Scopes.ShouldContain(SpikeClients.ApiScope);
    }

    [Test]
    public async Task Token_ReturnsInvalidGrant_WhenCodeVerifierIsWrong()
    {
        // Arrange
        using var browser = _factory.CreateBrowser();
        var (_, challenge) = Flows.Pkce();
        var (otherVerifier, _) = Flows.Pkce();
        var code = await Flows.AuthorizeCode(browser, challenge);

        // Act
        var tokens = await Flows.RedeemCode(browser, code, otherVerifier);

        // Assert
        tokens.Error.ShouldBe("invalid_grant");
        tokens.AccessToken.ShouldBeNull();
    }

    [Test]
    public async Task Token_ReturnsInvalidGrant_WhenCodeIsRedeemedTwice()
    {
        // Arrange
        using var browser = _factory.CreateBrowser();
        var (verifier, challenge) = Flows.Pkce();
        var code = await Flows.AuthorizeCode(browser, challenge);
        await Flows.RedeemCode(browser, code, verifier);

        // Act
        var second = await Flows.RedeemCode(browser, code, verifier);

        // Assert
        second.Error.ShouldBe("invalid_grant");
    }

    [Test]
    public async Task Authorize_ReturnsInvalidRequest_WhenCodeChallengeIsMissing()
    {
        // Arrange
        using var browser = _factory.CreateBrowser();
        await Flows.SignInParent(browser);
        var uri = new Uri(
            "/connect/authorize?client_id=web-panel&response_type=code&scope=openid%20api"
                + $"&redirect_uri={Uri.EscapeDataString(Flows.WebRedirectUri)}",
            UriKind.Relative
        );

        // Act
        using var response = await browser.GetAsync(uri);

        // Assert: OpenIddict answers with an error page, not with a redirect to the client.
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("error:invalid_request");
    }

    [Test]
    public async Task Authorize_RejectsRequest_WhenRedirectUriIsNotRegistered()
    {
        // Arrange
        using var browser = _factory.CreateBrowser();
        await Flows.SignInParent(browser);
        var (_, challenge) = Flows.Pkce();

        // Act
        using var response = await browser.GetAsync(Flows.AuthorizeUri(challenge, "http://evil.example/callback"));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Authorize_RedirectsToLogin_WhenParentIsNotSignedIn()
    {
        // Arrange
        using var browser = _factory.CreateBrowser();
        var (_, challenge) = Flows.Pkce();

        // Act
        using var response = await browser.GetAsync(Flows.AuthorizeUri(challenge));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldContain("/account/login?returnUrl=");
    }

    [Test]
    public async Task Authorize_RedirectsWithLoginRequired_WhenPromptIsNoneAndParentIsNotSignedIn()
    {
        // Arrange: the web panel's silent sign-in in a hidden iframe.
        using var browser = _factory.CreateBrowser();
        var (_, challenge) = Flows.Pkce();
        var uri = new Uri(Flows.AuthorizeUri(challenge).OriginalString + "&prompt=none", UriKind.Relative);

        // Act
        using var response = await browser.GetAsync(uri);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var location = response.Headers.Location!;
        location.GetLeftPart(UriPartial.Path).ShouldBe(Flows.WebRedirectUri);
        location.Query.ShouldContain("error=login_required");
    }

    private async Task<string> ParentId()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        return (await users.FindByEmailAsync(SpikeClients.SeededParentEmail))!.Id;
    }
}
