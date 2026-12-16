using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.Api.RateLimiting;

public static class RateLimitRejection
{
    extension(IServiceCollection services)
    {
        // Host-wide: modules only add policies, so the last configure delegate cannot replace this behavior.
        public IServiceCollection AddRateLimitRejection() =>
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = (context, _) =>
                {
                    SetRetryAfter(context);
                    return ValueTask.CompletedTask;
                };
            });
    }

    private static void SetRetryAfter(OnRejectedContext context)
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            context.HttpContext.Response.Headers.RetryAfter = FormatSeconds(retryAfter);
    }

    private static string FormatSeconds(TimeSpan value) =>
        Math.Ceiling(value.TotalSeconds).ToString(CultureInfo.InvariantCulture);
}
