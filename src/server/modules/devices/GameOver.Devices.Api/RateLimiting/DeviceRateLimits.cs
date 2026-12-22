using System.Threading.RateLimiting;
using GameOver.BuildingBlocks.Api.RateLimiting;
using GameOver.BuildingBlocks.Application.Callers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Api.RateLimiting;

internal static class DeviceRateLimits
{
    public const string DeviceReport = "DeviceReport";
    public const string AccountsReport = "AccountsReport";
    public const string PairingStart = "PairingStart";
    public const string PairingPoll = "PairingPoll";
    public const string PairingIdRouteValue = "pairingId";
    private const string PairingPollIdLimiter = "PairingPollId";
    private const int PairingStartPermitLimit = 20;
    private const int PairingPollNetworkPermitLimit = 600;
    private const int PairingPollIdPermitLimit = 30;

    extension(IServiceCollection services)
    {
        public IServiceCollection AddDeviceRateLimits() =>
            services
                .AddSingleton<IPairingAttemptLimits, PairingAttemptLimits>()
                .AddKeyedSingleton(PairingPollIdLimiter, (_, _) => CreatePairingPollIdLimiter())
                .AddRateLimiter(options =>
                {
                    options.AddPolicy(DeviceReport, DeviceReportPartition);
                    options.AddPolicy(AccountsReport, DeviceReportPartition);
                    options.AddPolicy(PairingStart, context =>
                        NetworkPartition(context, PairingStartPermitLimit, TimeSpan.FromMinutes(10))
                    );
                    options.AddPolicy(PairingPoll, context =>
                        NetworkPartition(context, PairingPollNetworkPermitLimit, TimeSpan.FromMinutes(1))
                    );
                });
    }

    // The poll limits are chained: the network policy runs in the rate limiting middleware, and the per-pairing
    // limit runs after it in an endpoint filter. A request refused by its network never creates a pairing partition.
    extension(RouteHandlerBuilder endpoint)
    {
        public RouteHandlerBuilder RequirePairingPollLimits() =>
            endpoint.RequireRateLimiting(PairingPoll).AddEndpointFilter(LimitPerPairing);
    }

    private static RateLimitPartition<Guid> DeviceReportPartition(HttpContext context) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.RequestServices.GetRequiredService<ICallerContext>().RequiredDeviceId,
            _ => Window(6, TimeSpan.FromMinutes(1))
        );

    private static RateLimitPartition<string> NetworkPartition(HttpContext context, int permitLimit, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(ClientNetwork.Of(context.Connection.RemoteIpAddress), _ =>
            Window(permitLimit, window)
        );

    private static PartitionedRateLimiter<Guid> CreatePairingPollIdLimiter() =>
        PartitionedRateLimiter.Create<Guid, Guid>(pairingId =>
            RateLimitPartition.GetFixedWindowLimiter(pairingId, _ =>
                Window(PairingPollIdPermitLimit, TimeSpan.FromMinutes(1))
            )
        );

    private static async ValueTask<object?> LimitPerPairing(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    )
    {
        var limiter = context.HttpContext.RequestServices.GetRequiredKeyedService<PartitionedRateLimiter<Guid>>(
            PairingPollIdLimiter
        );
        var pairingId = Guid.Parse((string)context.HttpContext.Request.RouteValues[PairingIdRouteValue]!);
        using var lease = limiter.AttemptAcquire(pairingId);
        if (lease.IsAcquired)
            return await next(context);

        RateLimitRejection.SetRetryAfter(context.HttpContext.Response, lease);
        return TypedResults.StatusCode(StatusCodes.Status429TooManyRequests);
    }

    private static FixedWindowRateLimiterOptions Window(int permitLimit, TimeSpan window) =>
        new()
        {
            PermitLimit = permitLimit,
            Window = window,
            QueueLimit = 0,
        };
}
