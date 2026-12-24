using System.Net.Http.Headers;
using System.Text.Json;
using GameOver.Server.E2ETests.Oidc;
using GameOver.Server.E2ETests.Settings;
using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Provider;

internal sealed class ZitadelAdmin
{
    private static readonly HttpClient _withoutRedirects = new(new HttpClientHandler { AllowAutoRedirect = false });
    private static readonly TimeSpan _clientTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _clientPollInterval = TimeSpan.FromMilliseconds(500);

    private readonly HttpClient _http;
    private readonly Uri _authority;
    private readonly string _token;
    private readonly OidcClient _oidc;

    public ZitadelAdmin(HttpClient http, Uri authority, string token, OidcClient oidc)
    {
        _http = http;
        _authority = authority;
        _token = token;
        _oidc = oidc;
    }

    public Task SetEmail(string userId, string email, EmailState state, CancellationToken cancellationToken) =>
        Send(
            HttpMethod.Put,
            $"/management/v1/users/{userId}/email",
            new { email, isEmailVerified = state == EmailState.Verified },
            cancellationToken
        );

    public Task SetFirstName(string userId, string firstName, CancellationToken cancellationToken) =>
        Send(
            HttpMethod.Put,
            $"/management/v1/users/{userId}/profile",
            new
            {
                firstName,
                lastName = "Parent",
                displayName = $"{firstName} Parent",
            },
            cancellationToken
        );

    public async Task<SecondOidcApp> CreateClient(string projectId, CancellationToken cancellationToken)
    {
        var path = $"/management/v1/projects/{projectId}/apps/oidc";
        var created = await Send(HttpMethod.Post, path, NewClient(), cancellationToken);
        var credentials = new OidcClientCredentials(Text(created, "clientId"), Text(created, "clientSecret"));
        var client = new SecondOidcApp(this, projectId, Text(created, "appId"), credentials);
        try
        {
            await WaitUntilUsable(credentials, cancellationToken);
            return client;
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
    }

    public Task DeleteClient(string projectId, string appId, CancellationToken cancellationToken) =>
        Send(HttpMethod.Delete, $"/management/v1/projects/{projectId}/apps/{appId}", null, cancellationToken);

    // The same searches as in zitadel-bootstrap.cs.
    public async Task<ProviderObjects> CountBootstrapObjects(CancellationToken cancellationToken)
    {
        var projects = await Search("/management/v1/projects", NameQuery("GameOver"), cancellationToken);
        var appsPath = $"/management/v1/projects/{Id(projects[0])}/apps";
        var panels = await Search(appsPath, NameQuery("web-panel"), cancellationToken);
        var users = await Search("/management/v1/users", UserNameQuery("gameover-api"), cancellationToken);
        var keys = await Search($"/management/v1/users/{Id(users[0])}/keys", new { }, cancellationToken);
        var mailProviders = await Search("/admin/v1/email", new { }, cancellationToken);
        return new ProviderObjects(
            projects.Count,
            panels.Count,
            users.Count,
            keys.Count,
            mailProviders.Count(provider => Text(provider, "description") == "Mailpit")
        );
    }

    private static object NameQuery(string name) =>
        new { queries = new[] { new { nameQuery = new { name, method = "TEXT_QUERY_METHOD_EQUALS" } } } };

    private static object UserNameQuery(string userName) =>
        new { queries = new[] { new { userNameQuery = new { userName, method = "TEXT_QUERY_METHOD_EQUALS" } } } };

    private static object NewClient() =>
        new
        {
            name = $"e2e-{Guid.NewGuid():N}",
            redirectUris = new[] { E2ESettings.RedirectUri },
            responseTypes = new[] { "OIDC_RESPONSE_TYPE_CODE" },
            grantTypes = new[] { "OIDC_GRANT_TYPE_AUTHORIZATION_CODE" },
            appType = "OIDC_APP_TYPE_WEB",
            authMethodType = "OIDC_AUTH_METHOD_TYPE_BASIC",
            accessTokenType = "OIDC_TOKEN_TYPE_JWT",
            devMode = true,
        };

    private static string Id(JsonElement item) => Text(item, "id");

    private static string Text(JsonElement item, string name) => item.GetProperty(name).GetString()!;

    private async Task<IReadOnlyList<JsonElement>> Search(string path, object body, CancellationToken cancellationToken)
    {
        var response = await Send(HttpMethod.Post, $"{path}/_search", body, cancellationToken);
        return response.TryGetProperty("result", out var result) ? [.. result.EnumerateArray()] : [];
    }

    // The provider can refuse the authorization of a client it has just created.
    private async Task WaitUntilUsable(OidcClientCredentials client, CancellationToken cancellationToken)
    {
        var url = _oidc.CreateAuthorization(client, OidcClient.DefaultScopes).Url;
        var isAccepted = await Polling.Until(
            token => IsRedirected(url, token),
            _clientTimeout,
            _clientPollInterval,
            cancellationToken
        );
        if (!isAccepted)
            throw new TimeoutException("The provider does not accept its new client.");
    }

    private static async Task<bool> IsRedirected(Uri url, CancellationToken cancellationToken)
    {
        using var response = await _withoutRedirects.GetAsync(url, cancellationToken);
        return response.Headers.Location is not null;
    }

    private async Task<JsonElement> Send(
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(method, new Uri(_authority, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"{method} {path} gave HTTP {(int)response.StatusCode}.");
        return JsonElement.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
    }
}
