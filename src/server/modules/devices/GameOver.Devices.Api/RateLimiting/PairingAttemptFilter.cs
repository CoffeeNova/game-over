using GameOver.BuildingBlocks.Api.RateLimiting;
using GameOver.BuildingBlocks.Application.Callers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Api.RateLimiting;

internal static class PairingAttemptFilter
{
    private const string ConcurrencyRetryAfterSeconds = "1";

    extension(RouteHandlerBuilder endpoint)
    {
        public RouteHandlerBuilder RequirePairingAttemptLimits() => endpoint.AddEndpointFilter(Limit);
    }

    // The concurrency lease is held until the endpoint has finished or thrown, then released by the using declaration.
    internal static async ValueTask<object?> Limit(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var services = context.HttpContext.RequestServices;
        var limits = services.GetRequiredService<IPairingAttemptLimits>();
        var parentId = services.GetRequiredService<ICallerContext>().RequiredParentId;
        using var inFlight = limits.Enter(parentId);
        if (!inFlight.IsAcquired)
            return TooManyRequests(context.HttpContext.Response);

        using var admitted = limits.Admit(parentId);
        if (admitted.IsAcquired)
            return await next(context);

        RateLimitRejection.SetRetryAfter(context.HttpContext.Response, admitted);
        return TypedResults.StatusCode(StatusCodes.Status429TooManyRequests);
    }

    private static StatusCodeHttpResult TooManyRequests(HttpResponse response)
    {
        response.Headers.RetryAfter = ConcurrencyRetryAfterSeconds;
        return TypedResults.StatusCode(StatusCodes.Status429TooManyRequests);
    }
}
