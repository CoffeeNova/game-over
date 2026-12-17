using System.Threading.RateLimiting;
using GameOver.BuildingBlocks.Api.RateLimiting;
using GameOver.BuildingBlocks.Application.Callers;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Api.RateLimiting;

internal static class DeviceRateLimits
{
    private static readonly TimeSpan _pairingStartWindow = TimeSpan.FromMinutes(10);

    public const string DeviceReport = "DeviceReport";
    public const string PairingStart = "PairingStart";
    private const int PairingStartPermitLimit = 20;

    extension(IServiceCollection services)
    {
        public IServiceCollection AddDeviceRateLimits() =>
            services.AddRateLimiter(options =>
            {
                options.AddPolicy(PairingStart, context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        ClientNetwork.Of(context.Connection.RemoteIpAddress),
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = PairingStartPermitLimit,
                            Window = _pairingStartWindow,
                            QueueLimit = 0,
                        }
                    )
                );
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
}
