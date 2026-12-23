using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameOver.Server.E2ETests.Settings;

namespace GameOver.Server.E2ETests.Oidc;

internal sealed class OidcClient
{
    public static readonly IReadOnlyList<string> DefaultScopes = ["openid", "profile", "email"];

    private readonly HttpClient _http;
    private readonly E2ESettings _settings;
    private readonly Uri _authorizationEndpoint;
    private readonly Uri _tokenEndpoint;
    private readonly Uri _userInfoEndpoint;
    private readonly Uri _endSessionEndpoint;

    public OidcClient(
        HttpClient http,
        E2ESettings settings,
        Uri authorizationEndpoint,
        Uri tokenEndpoint,
        Uri userInfoEndpoint,
        Uri endSessionEndpoint
    )
    {
        _http = http;
        _settings = settings;
        _authorizationEndpoint = authorizationEndpoint;
        _tokenEndpoint = tokenEndpoint;
        _userInfoEndpoint = userInfoEndpoint;
        _endSessionEndpoint = endSessionEndpoint;
    }

    public static async Task<OidcClient> Discover(
        HttpClient http,
        E2ESettings settings,
        CancellationToken cancellationToken
    )
    {
        var uri = new Uri(settings.Authority, "/.well-known/openid-configuration");
        using var response = await http.GetAsync(uri, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await ReadJson(response, cancellationToken);
        var root = document.RootElement;
        return new OidcClient(
            http,
            settings,
            Endpoint(root, "authorization_endpoint"),
            Endpoint(root, "token_endpoint"),
            Endpoint(root, "userinfo_endpoint"),
            Endpoint(root, "end_session_endpoint")
        );
    }

    public AuthorizationRequest CreateAuthorization() =>
        CreateAuthorization(new OidcClientCredentials(_settings.ClientId, _settings.ClientSecret), DefaultScopes);

    public AuthorizationRequest CreateAuthorization(OidcClientCredentials client, IReadOnlyList<string> scopes)
    {
        var state = RandomValue();
        var verifier = RandomValue();
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var scope = $"{string.Join(' ', scopes)} urn:zitadel:iam:org:project:id:{_settings.ProjectId}:aud";
        var url = WithQuery(
            _authorizationEndpoint,
            ("response_type", "code"),
            ("client_id", client.ClientId),
            ("redirect_uri", E2ESettings.RedirectUri),
            ("scope", scope),
            ("state", state),
            ("nonce", RandomValue()),
            ("code_challenge", challenge),
            ("code_challenge_method", "S256")
        );
        return new AuthorizationRequest(url, state, verifier, client);
    }

    public async Task<TokenResponse> ExchangeCode(
        string code,
        AuthorizationRequest request,
        CancellationToken cancellationToken
    )
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, _tokenEndpoint);
        var credentials =
            $"{Uri.EscapeDataString(request.Client.ClientId)}:{Uri.EscapeDataString(request.Client.ClientSecret)}";
        message.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials))
        );
        message.Content = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = E2ESettings.RedirectUri,
                ["code_verifier"] = request.CodeVerifier,
            }
        );
        using var response = await _http.SendAsync(message, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await ReadJson(response, cancellationToken);
        return new TokenResponse(
            RequiredString(document.RootElement, "access_token"),
            RequiredString(document.RootElement, "id_token")
        );
    }

    public async Task<JsonElement> GetUserInfo(string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _userInfoEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await ReadJson(response, cancellationToken);
        return document.RootElement.Clone();
    }

    public Uri CreateEndSession(string idToken) =>
        WithQuery(
            _endSessionEndpoint,
            ("id_token_hint", idToken),
            ("post_logout_redirect_uri", E2ESettings.PostLogoutRedirectUri)
        );

    private static async Task<JsonDocument> ReadJson(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private static Uri Endpoint(JsonElement root, string name) => new(RequiredString(root, name));

    private static string RequiredString(JsonElement root, string name) =>
        root.GetProperty(name).GetString() ?? throw new InvalidOperationException($"Missing OIDC field: {name}");

    private static string RandomValue() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Base64Url(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static Uri WithQuery(Uri endpoint, params ReadOnlySpan<(string Key, string Value)> parameters)
    {
        var query = string.Join(
            "&",
            parameters.ToArray().Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}")
        );
        return new Uri($"{endpoint}{(string.IsNullOrEmpty(endpoint.Query) ? "?" : "&")}{query}");
    }
}
