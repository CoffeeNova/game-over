using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

internal sealed record ParentTokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

// The custom login UI flow of Zitadel: https://zitadel.com/docs/guides/integrate/login-ui/oidc-standard
internal static class ParentSignIn
{
    private const string TokenPath = "/oauth/v2/token";

    // Registered for web-panel. Nothing listens there and nothing calls it: the code is read from the answer.
    private const string RedirectUri = "http://localhost:5090/signin-oidc";
    private const int SessionRetries = 3;
    private static readonly TimeSpan DefaultRetryAfter = TimeSpan.FromSeconds(10);

    public static async Task<ParentTokens> SignIn(string userId, CancellationToken cancellationToken)
    {
        var client = await Settings.LoadPanelClient(cancellationToken);
        var verifier = RandomText();
        using var anonymous = LocalHttp.Create(ZitadelUsers.Url);
        using var login = LocalHttp.Create(ZitadelUsers.Url, await ZitadelTokens.LoginClient(cancellationToken));

        var authRequest = await Authorize(anonymous, client, verifier, cancellationToken);
        var session = await CreateSession(login, userId, cancellationToken);
        var code = await FinishAuthorization(login, authRequest, session, cancellationToken);
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
            ["code_verifier"] = verifier,
        };
        var reply = await RequestToken(client, form, cancellationToken);
        return ReadTokens(reply.Require("Requesting the parent token"), refreshToken: null);
    }

    // Null when Zitadel refuses the refresh token, for example because it was used or has expired.
    public static async Task<ParentTokens?> Renew(string refreshToken, CancellationToken cancellationToken)
    {
        var client = await Settings.LoadPanelClient(cancellationToken);
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["scope"] = Scope(client),
        };
        var reply = await RequestToken(client, form, cancellationToken);
        return reply.Status is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized
            ? null
            : ReadTokens(reply.Require("Renewing the parent token"), refreshToken);
    }

    private static async Task<string> Authorize(
        HttpClient http,
        PanelClient client,
        string verifier,
        CancellationToken cancellationToken
    )
    {
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var query = new Dictionary<string, string>
        {
            ["client_id"] = client.ClientId,
            ["redirect_uri"] = RedirectUri,
            ["response_type"] = "code",
            ["scope"] = Scope(client),
            ["state"] = RandomText(),
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
        };
        var path = $"/oauth/v2/authorize?{Encode(query)}";
        var reply = await http.Send(HttpMethod.Get, path, null, cancellationToken);
        return QueryValue(reply.Location, "authRequest")
            ?? throw new ScriptFailure($"Starting the sign-in failed with {(int)reply.Status}.");
    }

    private static async Task<JsonObject> CreateSession(
        HttpClient http,
        string userId,
        CancellationToken cancellationToken
    )
    {
        for (var attempt = 0; ; attempt++)
        {
            var user = new JsonObject { ["user"] = new JsonObject { ["userId"] = userId } };
            using var content = LocalHttp.Json(new JsonObject { ["checks"] = user });
            var reply = await http.Send(HttpMethod.Post, "/v2/sessions", content, cancellationToken);
            if (reply.Status != HttpStatusCode.TooManyRequests || attempt == SessionRetries)
                return reply.Require("Opening the sign-in session");

            var delay = reply.RetryAfter is { } wait && wait > TimeSpan.Zero ? wait : DefaultRetryAfter;
            Console.WriteLine($"The proxy allows one sign-in per 10 seconds: waiting {delay.TotalSeconds:0} s.");
            await Task.Delay(delay, cancellationToken);
        }
    }

    private static async Task<string> FinishAuthorization(
        HttpClient http,
        string authRequest,
        JsonObject session,
        CancellationToken cancellationToken
    )
    {
        var identity = new JsonObject
        {
            ["sessionId"] = session.Text("sessionId"),
            ["sessionToken"] = session.Text("sessionToken"),
        };
        using var content = LocalHttp.Json(new JsonObject { ["session"] = identity });
        var path = $"/v2/oidc/auth_requests/{Uri.EscapeDataString(authRequest)}";
        var reply = await http.Send(HttpMethod.Post, path, content, cancellationToken);
        var callback = new Uri(reply.Require("Finishing the sign-in").Text("callbackUrl"));
        return QueryValue(callback, "code") ?? throw new ScriptFailure("Finishing the sign-in returned no code.");
    }

    private static async Task<JsonReply> RequestToken(
        PanelClient client,
        Dictionary<string, string> form,
        CancellationToken cancellationToken
    )
    {
        using var http = LocalHttp.Create(ZitadelUsers.Url);
        var credentials = $"{Uri.EscapeDataString(client.ClientId)}:{Uri.EscapeDataString(client.ClientSecret)}";
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes(credentials))
        );
        using var content = new FormUrlEncodedContent(form);
        return await http.Send(HttpMethod.Post, TokenPath, content, cancellationToken);
    }

    // Zitadel can replace the refresh token with every answer; without a new one the old one stays valid.
    private static ParentTokens ReadTokens(JsonObject body, string? refreshToken) =>
        new(
            body.Text("access_token"),
            body["refresh_token"]?.GetValue<string>() ?? refreshToken ?? body.Text("refresh_token"),
            DateTimeOffset.UtcNow.AddSeconds(body["expires_in"]!.Integer())
        );

    private static string Scope(PanelClient client) =>
        $"openid profile email offline_access urn:zitadel:iam:org:project:id:{client.ProjectId}:aud";

    private static string RandomText() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private static string Encode(Dictionary<string, string> values) =>
        string.Join('&', values.Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value)}"));

    private static string? QueryValue(Uri? address, string name)
    {
        var text = address?.OriginalString ?? string.Empty;
        var prefix = $"{name}=";
        return text[(text.IndexOf('?', StringComparison.Ordinal) + 1)..]
            .Split('&')
            .Where(pair => pair.StartsWith(prefix, StringComparison.Ordinal))
            .Select(pair => Uri.UnescapeDataString(pair[prefix.Length..]))
            .FirstOrDefault();
    }
}
