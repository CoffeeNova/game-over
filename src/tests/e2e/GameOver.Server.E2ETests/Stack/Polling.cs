using System.Diagnostics;

namespace GameOver.Server.E2ETests.Stack;

internal static class Polling
{
    // Checks at least once. False when the check did not pass within the timeout.
    public static async Task<bool> Until(
        Func<CancellationToken, Task<bool>> check,
        TimeSpan timeout,
        TimeSpan interval,
        CancellationToken cancellationToken
    )
    {
        var elapsed = Stopwatch.StartNew();
        while (!await check(cancellationToken))
        {
            if (elapsed.Elapsed >= timeout)
                return false;
            await Task.Delay(interval, cancellationToken);
        }
        return true;
    }
}
