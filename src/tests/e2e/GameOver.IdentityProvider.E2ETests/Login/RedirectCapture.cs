using System.Diagnostics;
using System.Web;
using GameOver.IdentityProvider.E2ETests.Settings;
using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Login;

internal sealed class RedirectCapture : IDisposable
{
    private readonly Lock _gate = new();
    private readonly List<Uri> _redirects = [];
    private readonly HashSet<string> _seen = [with(StringComparer.Ordinal)];
    private TaskCompletionSource _changed = NewSignal();
    private IBrowserContext? _context;

    public bool HasRedirect
    {
        get
        {
            lock (_gate)
                return _seen.Count > 0;
        }
    }

    public void Dispose()
    {
        if (_context is not null)
            _context.Request -= OnRequest;
    }

    public static async Task<RedirectCapture> Create(IBrowserContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var capture = new RedirectCapture { _context = context };
        context.Request += capture.OnRequest;
        await context.RouteAsync($"{E2ESettings.ClientOrigin}/**", capture.Handle);
        return capture;
    }

    public async Task<string> WaitForCode(string expectedState, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var uri = await WaitFor(
            uri => MatchesAuthorization(uri, expectedState),
            timeout,
            MatchHandling.Remove,
            cancellationToken
        ) ?? throw new TimeoutException("The authorization redirect did not arrive.");
        return ReadCode(uri, expectedState);
    }

    public async Task<bool> ReceivesCode(string expectedState, TimeSpan wait, CancellationToken cancellationToken) =>
        await WaitFor(uri => MatchesAuthorization(uri, expectedState), wait, MatchHandling.Peek, cancellationToken)
            is not null;

    public async Task<Uri> WaitForPostLogout(TimeSpan timeout, CancellationToken cancellationToken) =>
        await WaitFor(
            uri => MatchesPath(uri, E2ESettings.PostLogoutRedirectUri),
            timeout,
            MatchHandling.Remove,
            cancellationToken
        ) ?? throw new TimeoutException("The post-logout redirect did not arrive.");

    internal void Record(Uri uri)
    {
        lock (_gate)
        {
            if (!_seen.Add(uri.AbsoluteUri))
                return;
            _redirects.Add(uri);
            var changed = _changed;
            _changed = NewSignal();
            changed.SetResult();
        }
    }

    internal static string ReadCode(Uri uri, string expectedState)
    {
        var query = HttpUtility.ParseQueryString(uri.Query);
        if (!string.Equals(query["state"], expectedState, StringComparison.Ordinal))
            throw new InvalidOperationException("The authorization redirect state did not match.");
        if (query["error"] is { } error)
            throw new InvalidOperationException($"Authorization failed: {error}: {query["error_description"]}");
        return query["code"] is { Length: > 0 } code
            ? code
            : throw new InvalidOperationException("The authorization redirect contained no code.");
    }

    private async Task Handle(IRoute route)
    {
        Record(new Uri(route.Request.Url));
        await route.FulfillAsync(new RouteFulfillOptions { Status = 200, Body = string.Empty });
    }

    private void OnRequest(object? sender, IRequest request)
    {
        if (request.Url.StartsWith($"{E2ESettings.ClientOrigin}/", StringComparison.Ordinal))
            Record(new Uri(request.Url));
    }

    private async Task<Uri?> WaitFor(
        Func<Uri, bool> matches,
        TimeSpan timeout,
        MatchHandling handling,
        CancellationToken cancellationToken
    )
    {
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (uri, changed) = Find(matches, handling);
            if (uri is not null)
                return uri;
            var remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
                return null;
            var completed = await Task.WhenAny(changed, Task.Delay(remaining, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            if (completed != changed)
                return null;
        }
    }

    private (Uri? Uri, Task Changed) Find(Func<Uri, bool> matches, MatchHandling handling)
    {
        lock (_gate)
        {
            var index = _redirects.FindIndex(uri => matches(uri));
            if (index < 0)
                return (null, _changed.Task);
            var uri = _redirects[index];
            if (handling == MatchHandling.Remove)
                _redirects.RemoveAt(index);
            return (uri, _changed.Task);
        }
    }

    private static bool MatchesAuthorization(Uri uri, string state) =>
        MatchesPath(uri, E2ESettings.RedirectUri)
        && string.Equals(HttpUtility.ParseQueryString(uri.Query)["state"], state, StringComparison.Ordinal);

    private static bool MatchesPath(Uri uri, string path) =>
        string.Equals(uri.GetLeftPart(UriPartial.Path), path, StringComparison.Ordinal);

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private enum MatchHandling
    {
        Peek,
        Remove,
    }
}
