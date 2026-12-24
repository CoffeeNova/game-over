using System.Net;
using System.Net.WebSockets;
using Microsoft.Net.Http.Headers;

namespace GameOver.Web.Host.IntegrationTests;

// A browser at the panel's origin. It keeps the panel's cookies itself, because .NET's cookie container does not send
// Secure cookies over http, and it never follows a redirect on its own.
internal sealed class PanelBrowser : IDisposable
{
    private readonly string _hostAddress;
    private readonly Dictionary<string, string> _cookies;
    private readonly HttpClient _client = new(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false });

    public PanelBrowser(string hostAddress, IReadOnlyDictionary<string, string> cookies)
    {
        _hostAddress = hostAddress;
        _cookies = [with(cookies)];
    }

    public IReadOnlyDictionary<string, string> Cookies => _cookies;

    public static IReadOnlyList<SetCookieHeaderValue> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues(HeaderNames.SetCookie, out var values)
            ? [.. SetCookieHeaderValue.ParseList([.. values])]
            : [];

    public Task<HttpResponseMessage> Get(string path) => Send(new HttpRequestMessage(HttpMethod.Get, path));

    // Sends the CSRF header, as the panel's scripts do.
    public Task<HttpResponseMessage> Send(HttpRequestMessage request)
    {
        request.Headers.Add("X-CSRF", "1");
        return SendAsIs(request);
    }

    // A navigation: no CSRF header.
    public Task<HttpResponseMessage> Navigate(string address) =>
        SendAsIs(new HttpRequestMessage(HttpMethod.Get, address));

    public async Task<HttpResponseMessage> SendAsIs(HttpRequestMessage request)
    {
        request.RequestUri = ToHost(request.RequestUri!.OriginalString);
        request.Headers.Add(HeaderNames.Cookie, _cookies.Select(cookie => $"{cookie.Key}={cookie.Value}"));
        var response = await _client.SendAsync(request);
        StoreCookies(response);
        return response;
    }

    // Opens the sign-in and the provider's page. Returns the callback address with which the provider answers.
    public async Task<string> StartSignIn(string returnUrl = "/")
    {
        using var login = await Navigate($"/auth/login?returnUrl={Uri.EscapeDataString(returnUrl)}");
        return await FollowToProvider(login);
    }

    public async Task<HttpResponseMessage> SignIn(string returnUrl = "/")
    {
        var callback = await StartSignIn(returnUrl);
        return await Navigate(callback);
    }

    public async Task AssertSignedIn()
    {
        using var user = await Get("/auth/user");
        user.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // Posts the sign-out form, as a page with this origin does.
    public Task<HttpResponseMessage> SignOut(string? origin = PanelHostFactory.PanelOrigin)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/auth/logout")
        {
            Content = new FormUrlEncodedContent([]),
        };
        if (origin is not null)
            request.Headers.Add(HeaderNames.Origin, origin);

        return SendAsIs(request);
    }

    // Opens the provider's page that a response redirects to. Returns where the provider redirects next.
    public async Task<string> FollowToProvider(HttpResponseMessage redirect)
    {
        using var page = await _client.GetAsync(redirect.Headers.Location);
        return page.Headers.Location.ShouldNotBeNull().OriginalString;
    }

    public ClientWebSocket CreateSocket(string? origin)
    {
        var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = true;
        socket.Options.SetRequestHeader(
            HeaderNames.Cookie,
            string.Join("; ", _cookies.Select(cookie => $"{cookie.Key}={cookie.Value}"))
        );
        if (origin is not null)
            socket.Options.SetRequestHeader(HeaderNames.Origin, origin);

        return socket;
    }

    public Uri SocketAddress(string path) => new UriBuilder(ToHost(path)) { Scheme = Uri.UriSchemeWs }.Uri;

    public void Dispose() => _client.Dispose();

    // The panel's public origin does not resolve in tests; the host listens on a loopback port.
    private Uri ToHost(string address) =>
        address.StartsWith('/')
            ? new Uri(_hostAddress + address)
            : new Uri(address.Replace(PanelHostFactory.PanelOrigin, _hostAddress, StringComparison.Ordinal));

    private void StoreCookies(HttpResponseMessage response)
    {
        foreach (var cookie in SetCookies(response))
        {
            if (cookie.Expires < DateTimeOffset.UtcNow)
                _cookies.Remove(cookie.Name.ToString());
            else
                _cookies[cookie.Name.ToString()] = cookie.Value.ToString();
        }
    }
}
