using System.Globalization;
using System.Threading.RateLimiting;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.Devices.Application.Callers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Api.RateLimiting;

internal static class DeviceRateLimits
{
    public const string DeviceReport = "DeviceReport";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddDeviceRateLimits() =>
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = (context, _) =>
                {
                    SetRetryAfter(context);
                    return ValueTask.CompletedTask;
                };
                options.AddPolicy(DeviceReport, context =>
                {
                    var caller = context.RequestServices.GetRequiredService<ICallerContext>();
                    return RateLimitPartition.GetFixedWindowLimiter(
                        caller.RequiredDeviceId,
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 6,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        }
                    );
                });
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
