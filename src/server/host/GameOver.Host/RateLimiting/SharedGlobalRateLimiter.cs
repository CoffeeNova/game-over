using System.Threading.RateLimiting;

namespace GameOver.Host.RateLimiting;

internal sealed class SharedGlobalRateLimiter : PartitionedRateLimiter<HttpContext>
{
    private readonly PartitionedRateLimiter<GlobalRateLimitAttempt> _chain;

    public SharedGlobalRateLimiter(
        PartitionedRateLimiter<HttpContext> existing,
        PartitionedRateLimiter<HttpContext> pollNetwork,
        PartitionedRateLimiter<HttpContext> pollPairing
    )
    {
        _chain = PartitionedRateLimiter.CreateChained(
            existing.WithTranslatedKey<GlobalRateLimitAttempt>(attempt => attempt.Context, leaveOpen: true),
            pollNetwork.WithTranslatedKey<GlobalRateLimitAttempt>(EnterPolling, leaveOpen: true),
            pollPairing.WithTranslatedKey<GlobalRateLimitAttempt>(attempt => attempt.Context, leaveOpen: true)
        );
    }

    public override RateLimiterStatistics? GetStatistics(HttpContext resource) =>
        _chain.GetStatistics(new GlobalRateLimitAttempt(resource));

    protected override RateLimitLease AttemptAcquireCore(HttpContext resource, int permitCount)
    {
        var attempt = new GlobalRateLimitAttempt(resource);
        var lease = _chain.AttemptAcquire(attempt, permitCount);
        // Poll stages never queue. Replay only their refusal, not an existing global limiter's refusal or grant.
        if (!lease.IsAcquired && attempt.ReachedPolling)
            resource.Items[this] = (permitCount, lease);
        return lease;
    }

    protected override ValueTask<RateLimitLease> AcquireAsyncCore(
        HttpContext resource,
        int permitCount,
        CancellationToken cancellationToken
    ) =>
        resource.Items.Remove(this, out var saved)
        && saved is ValueTuple<int, RateLimitLease> refusal
        && refusal.Item1 == permitCount
            ? ValueTask.FromResult(refusal.Item2)
            : _chain.AcquireAsync(new GlobalRateLimitAttempt(resource), permitCount, cancellationToken);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _chain.Dispose();
        base.Dispose(disposing);
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        await _chain.DisposeAsync();
        await base.DisposeAsyncCore();
    }

    private static HttpContext EnterPolling(GlobalRateLimitAttempt attempt)
    {
        attempt.ReachedPolling = true;
        return attempt.Context;
    }
}
