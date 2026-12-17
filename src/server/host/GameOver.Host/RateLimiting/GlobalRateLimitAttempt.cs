namespace GameOver.Host.RateLimiting;

internal sealed class GlobalRateLimitAttempt
{
    public GlobalRateLimitAttempt(HttpContext context) => Context = context;

    public HttpContext Context { get; }
    public bool ReachedPolling { get; set; }
}
