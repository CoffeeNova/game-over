using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenIddictSpike.Server;

namespace OpenIddictSpike.FlowTests;

public sealed record TokenResponse(
    string? AccessToken,
    string? RefreshToken,
    string? IdToken,
    int? ExpiresIn,
    string? Error,
    string? ErrorDescription
);

public sealed record DeviceAuthorizationResponse(
    string DeviceCode,
    string UserCode,
    string VerificationUri,
    string VerificationUriComplete,
    int ExpiresIn,
    int? Interval
);

/// <summary>Protocol steps driven over HTTP, as a browser, the web panel, or the Windows service would send them.</summary>
public static partial class Flows
{
    public const string WebRedirectUri = "http://localhost:5210/authentication/login-callback";

    private static readonly JsonSerializerOptions _snakeCase = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public static async Task SignInParent(HttpClient browser)
    {
        var page = await browser.GetStringAsync(new Uri("/account/login", UriKind.Relative));
        using var response = await browser.PostAsync(
            new Uri("/account/login", UriKind.Relative),
            Form(
                ("email", SpikeClients.SeededParentEmail),
                ("password", SpikeClients.SeededParentPassword),
                ("returnUrl", "/"),
                ("__RequestVerificationToken", AntiforgeryToken(page))
            )
        );
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect, "parent sign-in");
    }

    public static (string Verifier, string Challenge) Pkce()
    {
        var verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        return (verifier, challenge);
    }

    public static Uri AuthorizeUri(string challenge, string redirectUri = WebRedirectUri) =>
        new(
            "/connect/authorize?client_id=web-panel&response_type=code&scope=openid%20profile%20offline_access%20api"
                + $"&redirect_uri={Uri.EscapeDataString(redirectUri)}&state=spike-state"
                + $"&code_challenge={challenge}&code_challenge_method=S256",
            UriKind.Relative
        );

    /// <summary>Authorization request; signs the parent in when the server redirects to the login page.</summary>
    public static async Task<string> AuthorizeCode(HttpClient browser, string challenge)
    {
        using var first = await browser.GetAsync(AuthorizeUri(challenge));
        first.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        if (first.Headers.Location!.OriginalString.Contains("/account/login", StringComparison.Ordinal))
            await SignInParent(browser);

        using var second = await browser.GetAsync(AuthorizeUri(challenge));
        second.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var callback = second.Headers.Location!;
        callback.GetLeftPart(UriPartial.Path).ShouldBe(WebRedirectUri);
        var query = System.Web.HttpUtility.ParseQueryString(callback.Query);
        query["state"].ShouldBe("spike-state");
        return query["code"] ?? throw new InvalidOperationException($"No code in {callback}.");
    }

    public static Task<TokenResponse> RedeemCode(HttpClient client, string code, string verifier) =>
        Token(
            client,
            ("grant_type", "authorization_code"),
            ("client_id", SpikeClients.WebPanel),
            ("code", code),
            ("redirect_uri", WebRedirectUri),
            ("code_verifier", verifier)
        );

    public static async Task<TokenResponse> SignInWebPanel(SpikeFactory factory)
    {
        using var browser = factory.CreateBrowser();
        var (verifier, challenge) = Pkce();
        var code = await AuthorizeCode(browser, challenge);
        return await RedeemCode(browser, code, verifier);
    }

    public static async Task<DeviceAuthorizationResponse> StartDevice(HttpClient client)
    {
        using var response = await client.PostAsync(
            new Uri("/connect/device", UriKind.Relative),
            Form(("client_id", SpikeClients.WindowsDevice), ("scope", "api offline_access"))
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DeviceAuthorizationResponse>(_snakeCase))!;
    }

    public static async Task<HttpResponseMessage> SubmitUserCode(HttpClient browser, string userCode)
    {
        var page = await browser.GetStringAsync(new Uri("/connect/verify", UriKind.Relative));
        return await browser.PostAsync(
            new Uri("/connect/verify", UriKind.Relative),
            Form(("user_code", userCode), ("__RequestVerificationToken", AntiforgeryToken(page)))
        );
    }

    public static Task<TokenResponse> PollDevice(HttpClient client, string deviceCode) =>
        Token(
            client,
            ("grant_type", "urn:ietf:params:oauth:grant-type:device_code"),
            ("client_id", SpikeClients.WindowsDevice),
            ("device_code", deviceCode)
        );

    public static async Task<TokenResponse> PairDevice(SpikeFactory factory)
    {
        using var device = factory.CreateClient();
        var authorization = await StartDevice(device);

        using var browser = factory.CreateBrowser();
        await SignInParent(browser);
        using var approval = await SubmitUserCode(browser, authorization.UserCode);
        approval.StatusCode.ShouldBe(HttpStatusCode.Redirect, "user code approval");

        return await PollDevice(device, authorization.DeviceCode);
    }

    public static Task<TokenResponse> Refresh(HttpClient client, string clientId, string refreshToken) =>
        Token(client, ("grant_type", "refresh_token"), ("client_id", clientId), ("refresh_token", refreshToken));

    public static async Task<HttpResponseMessage> CallMe(HttpClient client, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/me", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await client.SendAsync(request);
    }

    public static async Task<MeResponse> Me(HttpClient client, string accessToken)
    {
        using var response = await CallMe(client, accessToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<MeResponse>())!;
    }

    private static Task<TokenResponse> Token(HttpClient client, params ReadOnlySpan<(string, string)> fields) =>
        PostToken(client, Form(fields));

    private static async Task<TokenResponse> PostToken(HttpClient client, FormUrlEncodedContent content)
    {
        using var disposable = content;
        using var response = await client.PostAsync(new Uri("/connect/token", UriKind.Relative), content);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(_snakeCase))!;
    }

    private static FormUrlEncodedContent Form(params ReadOnlySpan<(string Key, string Value)> fields)
    {
        List<KeyValuePair<string, string>> pairs = [];
        foreach (var (key, value) in fields)
            pairs.Add(new KeyValuePair<string, string>(key, value));
        return new FormUrlEncodedContent(pairs);
    }

    private static string AntiforgeryToken(string html) =>
        AntiforgeryField().Match(html) is { Success: true } match
            ? WebUtility.HtmlDecode(match.Groups[1].Value)
            : throw new InvalidOperationException("No antiforgery token in the page.");

    [GeneratedRegex("name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryField();
}
