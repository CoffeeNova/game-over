using System.Diagnostics;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Api.RateLimiting;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Devices.GetCurrentDevice;
using GameOver.Devices.Application.Devices.Models;
using GameOver.Devices.Application.Devices.ReportClient;
using GameOver.Shared.Contracts.Devices;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Devices.Api.Devices;

internal static class DeviceEndpoints
{
    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapDeviceEndpoints()
        {
            var devices = group
                .MapGroup("/devices/me")
                .RequireAuthorization(DeviceAccessPolicies.DeviceToken)
                .WithTags("Devices");
            devices.MapGet("", Get).Produces(StatusCodes.Status401Unauthorized);
            devices
                .MapPut("/client", Report)
                .RequireRateLimiting(DeviceRateLimits.DeviceReport)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status429TooManyRequests);
            return group;
        }
    }

    private static async Task<Results<Ok<DeviceResponse>, NotFound>> Get(
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new GetCurrentDeviceQuery(), cancellationToken);
        return result switch
        {
            DeviceModel device => TypedResults.Ok(DeviceResponseMapper.ToResponse(device)),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static async Task<Results<NoContent, ValidationProblem, NotFound>> Report(
        ReportClientRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(
            new ReportClientCommand(request.OsVersion, request.ClientVersion),
            cancellationToken
        );
        return result switch
        {
            DeviceModel => TypedResults.NoContent(),
            ValidationError error => TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { [string.Empty] = [.. error.Errors] }
            ),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }
}
