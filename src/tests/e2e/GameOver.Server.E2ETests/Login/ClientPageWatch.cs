using GameOver.Server.E2ETests.Settings;
using Microsoft.Playwright;

namespace GameOver.Server.E2ETests.Login;

// RedirectCapture reports a redirect to the client origin before Chromium shows a page for it: its error page, because
// nothing listens there, or the empty page of the route. A navigation that starts in between is interrupted by it.
internal sealed class ClientPageWatch
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);
    private readonly IPage _page;
    private TaskCompletionSource _settled = NewSignal();

    public ClientPageWatch(IPage page)
    {
        _page = page;
        _settled.SetResult();
        _page.Request += OnRequest;
        _page.FrameNavigated += OnFrameNavigated;
    }

    public Task WaitUntilSettled(CancellationToken cancellationToken) =>
        Volatile.Read(ref _settled).Task.WaitAsync(_timeout, cancellationToken);

    private void OnRequest(object? sender, IRequest request)
    {
        if (!request.IsNavigationRequest || request.Frame != _page.MainFrame)
            return;
        var next = NewSignal();
        if (!E2ESettings.IsClientUrl(request.Url))
            next.SetResult();
        Interlocked.Exchange(ref _settled, next).TrySetResult();
    }

    private void OnFrameNavigated(object? sender, IFrame frame)
    {
        if (frame == _page.MainFrame && IsClientPage(frame.Url))
            Volatile.Read(ref _settled).TrySetResult();
    }

    private static bool IsClientPage(string url) =>
        E2ESettings.IsClientUrl(url) || url.StartsWith("chrome-error://", StringComparison.Ordinal);

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
