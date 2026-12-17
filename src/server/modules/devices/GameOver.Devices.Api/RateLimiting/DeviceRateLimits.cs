using System.Threading.RateLimiting;
using GameOver.BuildingBlocks.Api.RateLimiting;
using GameOver.BuildingBlocks.Application.Callers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Api.RateLimiting;

internal static class DeviceRateLimits
{
    private static readonly TimeSpan _pairingStartWindow = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _pairingPollWindow = TimeSpan.FromMinutes(1);

    public const string DeviceReport = "DeviceReport";
    public const string PairingStart = "PairingStart";
    public const string PairingPoll = "PairingPoll";
    public const string PairingIdRouteValue = "pairingId";
    private const string PollNetworkLimiter = "PairingPollNetwork";
    private const string PollIdLimiter = "PairingPollId";
    private const int PairingStartPermitLimit = 20;
    private const int PairingPollIdPermitLimit = 30;

    extension(IServiceCollection services)
    {
        public IServiceCollection AddDeviceRateLimits() =>
            services
                .AddKeyedSingleton<PartitionedRateLimiter<HttpContext>>(PollNetworkLimiter, (_, _) =>
                    new PairingPollNetworkLimiter()
                )
                .AddKeyedSingleton(PollIdLimiter, (_, _) =>
                    PartitionedRateLimiter.Create<HttpContext, (bool, Guid)>(PollIdPartition)
                )
                .AddRateLimiter(options =>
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
                    options.AddPolicy(PairingPoll, _ => RateLimitPartition.GetNoLimiter(PairingPoll));
                });
    }

    public static (
        PartitionedRateLimiter<HttpContext> Network,
        PartitionedRateLimiter<HttpContext> PairingId
    ) GetPollLimiters(IServiceProvider services) =>
        (
            services.GetRequiredKeyedService<PartitionedRateLimiter<HttpContext>>(PollNetworkLimiter),
            services.GetRequiredKeyedService<PartitionedRateLimiter<HttpContext>>(PollIdLimiter)
        );

    internal static bool IsPairingPoll(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == PairingPoll;

    internal static FixedWindowRateLimiterOptions PollWindow(int permitLimit) =>
        new()
        {
            PermitLimit = permitLimit,
            Window = _pairingPollWindow,
            QueueLimit = 0,
        };

    private static RateLimitPartition<(bool, Guid)> PollIdPartition(HttpContext context) =>
        IsPairingPoll(context)
        && context.Request.RouteValues[PairingIdRouteValue] is string value
        && Guid.TryParse(value, out var pairingId)
            ? RateLimitPartition.GetFixedWindowLimiter((true, pairingId), _ => PollWindow(PairingPollIdPermitLimit))
            : RateLimitPartition.GetNoLimiter((false, Guid.Empty));
}
