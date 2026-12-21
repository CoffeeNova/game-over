using System.Net;
using System.Text.Json.Nodes;
using GameOver.Host.IntegrationTests.Identity.Parents;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

// The Zitadel v4.22 endpoints the device adapter calls, with user state in memory.
internal sealed class ZitadelFake : HttpMessageHandler
{
    public const string AccessToken = "management-token";
    public const string OrganizationId = "org-1";
    public const string NewKeyId = "new-key";
    public const string Active = "USER_STATE_ACTIVE";
    public const string Inactive = "USER_STATE_INACTIVE";

    private const string UsersPrefix = "/v2/users/";

    private readonly Lock _gate = new();

    public Dictionary<string, string> Users { get; } = [];

    public List<string> Keys { get; } = [];

    public bool RefuseDeactivation { get; set; }

    public bool FailUserRequests { get; set; }

    public List<FakeRequest> Requests { get; } = [];

    public JsonNode Body(HttpMethod method, string path) =>
        JsonNode.Parse(Requests.Last(request => request.Method == method && request.Path == path).Body)!;

    public string[] Path(HttpMethod method) =>
        [.. Requests.Where(request => request.Method == method).Select(request => request.Path)];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var path = request.RequestUri!.AbsolutePath;
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (_gate)
        {
            Requests.Add(new FakeRequest(request.Method, path, request.Headers.Authorization?.ToString(), body));
            return Route(request.Method, path, body);
        }
    }

    private HttpResponseMessage Route(HttpMethod method, string path, string body) =>
        (method.Method, path) switch
        {
            ("GET", "/.well-known/openid-configuration") => Discovery(),
            ("GET", "/keys") => ProviderResponses.Json(new { keys = Array.Empty<object>() }),
            ("POST", "/oauth/v2/token") => ProviderResponses.Json(
                new
                {
                    access_token = AccessToken,
                    token_type = "Bearer",
                    expires_in = 300,
                }
            ),
            ("GET", "/management/v1/orgs/me") => ProviderResponses.Json(new { org = new { id = OrganizationId } }),
            ("POST", "/v2/users/new") => Create(body),
            ("POST", "/v2/users/keys/search") => ProviderResponses.Json(
                new { result = Keys.Select(id => new { id }).ToArray() }
            ),
            _ => FailUserRequests
                ? new HttpResponseMessage(System.Net.HttpStatusCode.BadGateway)
                : UserRoute(method, path),
        };

    private HttpResponseMessage UserRoute(HttpMethod method, string path)
    {
        var segments = path[UsersPrefix.Length..].Split('/');
        var userId = Uri.UnescapeDataString(segments[0]);
        return (method.Method, segments.Length > 1 ? segments[1] : string.Empty) switch
        {
            ("GET", "") => GetUser(userId),
            ("POST", "metadata") => ProviderResponses.Json(new { }),
            ("POST", "keys") => ProviderResponses.Json(new { keyId = NewKeyId }),
            ("DELETE", "keys") => ProviderResponses.Json(new { }),
            ("POST", "deactivate") => Deactivate(userId),
            _ => throw new InvalidOperationException("Unexpected Zitadel request."),
        };
    }

    private static HttpResponseMessage Discovery() =>
        ProviderResponses.Json(
            new
            {
                issuer = TestIssuer.Authority,
                jwks_uri = $"{TestIssuer.Authority}/keys",
                token_endpoint = $"{TestIssuer.Authority}/oauth/v2/token",
            }
        );

    private HttpResponseMessage Create(string body)
    {
        var userId = JsonNode.Parse(body)!["userId"]!.GetValue<string>();
        if (!Users.TryAdd(userId, Active))
            return new HttpResponseMessage(HttpStatusCode.Conflict);
        return ProviderResponses.Json(new { id = userId });
    }

    private HttpResponseMessage GetUser(string userId) =>
        Users.TryGetValue(userId, out var state)
            ? ProviderResponses.Json(new { user = new { userId, state } })
            : new HttpResponseMessage(HttpStatusCode.NotFound);

    private HttpResponseMessage Deactivate(string userId)
    {
        if (!Users.TryGetValue(userId, out var state))
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        if (state == Inactive || RefuseDeactivation)
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        Users[userId] = Inactive;
        return ProviderResponses.Json(new { });
    }
}

internal sealed record FakeRequest(HttpMethod Method, string Path, string? Authorization, string Body);
