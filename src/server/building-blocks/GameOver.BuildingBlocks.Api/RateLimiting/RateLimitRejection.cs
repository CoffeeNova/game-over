using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.Api.RateLimiting;

public static class RateLimitRejection
{
    extension(IServiceCollection services)
    {
        // Set once for the host; module bootstraps add policies only.
        public IServiceCollection AddRateLimitRejection() =>
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = (context, _) =>
                {
                    SetRetryAfter(context.HttpContext.Response, context.Lease);
                    return ValueTask.CompletedTask;
                };
            });
    }

    // For a limiter that runs outside the rate limiting middleware, so its rejections match the middleware's.
    public static void SetRetryAfter(HttpResponse response, RateLimitLease lease)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(lease);
        if (lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            response.Headers.RetryAfter = FormatSeconds(retryAfter);
    }

    private static string FormatSeconds(TimeSpan value) =>
        Math.Ceiling(value.TotalSeconds).ToString(CultureInfo.InvariantCulture);
}
