using System.Threading.RateLimiting;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.Devices.Application.Callers;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Api.RateLimiting;

internal static class DeviceRateLimits
{
    public const string DeviceReport = "DeviceReport";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddDeviceRateLimits() =>
            services.AddRateLimiter(options => options.AddPolicy(DeviceReport, context =>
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
                }));
    }
}
