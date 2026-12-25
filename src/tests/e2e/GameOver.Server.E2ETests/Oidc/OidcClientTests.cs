using System.Net;
using System.Security.Cryptography;
using System.Text;
using GameOver.Server.E2ETests.Settings;

namespace GameOver.Server.E2ETests.Oidc;

public sealed class OidcClientTests
{
    [Test]
    public void CreateAuthorization_ReturnsUrlWithPkceS256_WhenCalled()
    {
        // Arrange
        var client = Client(new HttpClient());

        // Act
        var request = client.CreateAuthorization();
        var query = Parse(request.Url.Query);

        // Assert
        query["response_type"].ShouldBe("code");
        query["client_id"].ShouldBe("client");
        query["redirect_uri"].ShouldBe("http://localhost:5090/signin-oidc");
        query["code_challenge_method"].ShouldBe("S256");
        query["code_challenge"].ShouldBe(Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(request.CodeVerifier))));
        query["state"].ShouldBe(request.State);
        query["nonce"].ShouldNotBeNullOrWhiteSpace();
        query["scope"].ShouldBe("openid profile email urn:zitadel:iam:org:project:id:project:aud");
    }

    [Test]
    public void CreateAuthorization_UsesClientAndScopes_WhenGiven()
    {
        // Arrange
        var client = Client(new HttpClient());

        // Act
        var request = client.CreateAuthorization(
            new OidcClientCredentials("other", "other-secret"),
            ["openid", "email"]
        );

        // Assert
        var query = Parse(request.Url.Query);
        query["client_id"].ShouldBe("other");
        query["scope"].ShouldBe("openid email urn:zitadel:iam:org:project:id:project:aud");
        request.Client.ClientSecret.ShouldBe("other-secret");
    }

    [Test]
    public void CreateAuthorization_ReturnsNewStateAndVerifier_WhenCalledTwice()
    {
        // Arrange
        var client = Client(new HttpClient());

        // Act
        var first = client.CreateAuthorization();
        var second = client.CreateAuthorization();

        // Assert
        first.State.ShouldNotBe(second.State);
        first.CodeVerifier.ShouldNotBe(second.CodeVerifier);
    }

    [Test]
    public void CreateEndSession_ReturnsUrlWithHintAndPostLogoutUri_WhenIdTokenIsGiven()
    {
        // Arrange
        var client = Client(new HttpClient());

        // Act
        var query = Parse(client.CreateEndSession("id-token").Query);

        // Assert
        query["id_token_hint"].ShouldBe("id-token");
        query["post_logout_redirect_uri"].ShouldBe("http://localhost:5090/signout-callback-oidc");
    }

    [Test]
    public async Task ExchangeCode_SendsBasicAuthAndVerifier_WhenCodeIsGiven()
    {
        // Arrange
        var handler = new TokenHandler();
        var client = Client(new HttpClient(handler));
        var request = client.CreateAuthorization();

        // Act
        var tokens = await client.ExchangeCode("auth-code", request, CancellationToken.None);

        // Assert
        handler.Authorization.ShouldBe("Basic Y2xpZW50OnNlY3JldA==");
        var form = Parse(handler.Body);
        form["grant_type"].ShouldBe("authorization_code");
        form["code"].ShouldBe("auth-code");
        form["code_verifier"].ShouldBe(request.CodeVerifier);
        form["redirect_uri"].ShouldBe("http://localhost:5090/signin-oidc");
        tokens.AccessToken.ShouldBe("access-token");
        tokens.IdToken.ShouldBe("id-token");
    }

    private static OidcClient Client(HttpClient http) =>
        new(
            http,
            new E2ESettings(
                new Uri("http://localhost:8080"),
                new Uri("http://localhost:8025"),
                new Uri("http://localhost:5081"),
                "client",
                "secret",
                "project"
            ),
            new Uri("http://localhost:8080/authorize"),
            new Uri("http://localhost:8080/token"),
            new Uri("http://localhost:8080/userinfo"),
            new Uri("http://localhost:8080/logout")
        );

    private static Dictionary<string, string> Parse(string text) =>
        text.TrimStart('?')
            .Split('&')
            .Select(part => part.Split('=', 2))
            .ToDictionary(
                pair => Uri.UnescapeDataString(pair[0].Replace('+', ' ')),
                pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')),
                StringComparer.Ordinal
            );

    private static string Base64Url(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class TokenHandler : HttpMessageHandler
    {
        public string? Authorization { get; private set; }
        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Authorization = request.Headers.Authorization?.ToString();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"access_token":"access-token","id_token":"id-token"}""",
                    Encoding.UTF8,
                    "application/json"
                ),
            };
        }
    }
}
