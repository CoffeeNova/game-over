using System.Collections.Concurrent;
using System.Web;
using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Login;

internal sealed class RedirectCapture : IDisposable
{
    private readonly ConcurrentQueue<Uri> _redirects = new();
    private readonly SemaphoreSlim _received = new(0);
    private int _count;

    public bool HasRedirect => Volatile.Read(ref _count) > 0;

    public void Dispose() => _received.Dispose();

    public static async Task<RedirectCapture> Create(IBrowserContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var capture = new RedirectCapture();
        await context.RouteAsync("http://localhost:5090/**", capture.Handle);
        return capture;
    }

    public async Task<string> WaitForCode(string expectedState, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (!await _received.WaitAsync(timeout, cancellationToken))
            throw new TimeoutException("The authorization redirect did not arrive.");
        if (!_redirects.TryDequeue(out var uri))
            throw new InvalidOperationException("The authorization redirect was not recorded.");
        return ReadCode(uri, expectedState);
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
        _redirects.Enqueue(new Uri(route.Request.Url));
        Interlocked.Increment(ref _count);
        _received.Release();
        await route.FulfillAsync(new RouteFulfillOptions { Status = 200, Body = string.Empty });
    }
}
