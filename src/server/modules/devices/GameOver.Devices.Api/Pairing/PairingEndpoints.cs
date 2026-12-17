using System.Diagnostics;
using GameOver.BuildingBlocks.Api;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Api.RateLimiting;
using GameOver.Devices.Application.Pairing.Compensation;
using GameOver.Devices.Application.Pairing.GetPairingStatus;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Application.Pairing.StartPairing;
using GameOver.Shared.Contracts.Devices;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Devices.Api.Pairing;

internal static class PairingEndpoints
{
    private const string Requests = "/devices/pairing-requests";
    private const string PollRequest = $"{Requests}/{{{DeviceRateLimits.PairingIdRouteValue}:guid}}";
    private const int StartBodyLimit = 8192;
    private const string CapacityRetryDelay = "60";

    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapPairingEndpoints()
        {
            group
                .MapPost(Requests, Start)
                .WithTags("Devices")
                .AllowAnonymous()
                .WithMetadata(new RequestSizeLimitAttribute(StartBodyLimit))
                .RequireRateLimiting(DeviceRateLimits.PairingStart)
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status429TooManyRequests)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
            group
                .MapGet(PollRequest, GetPairingRequest)
                .WithTags("Devices")
                .AllowAnonymous()
                .RequireRateLimiting(DeviceRateLimits.PairingPoll)
                .Produces(StatusCodes.Status429TooManyRequests)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
            return group;
        }
    }

    private static async Task<Results<Created<PairingRequestResponse>, ValidationProblem, ProblemHttpResult>> Start(
        StartPairingRequest request,
        IStartPairing pairing,
        HttpContext context,
        CancellationToken cancellationToken
    )
    {
        var result = await pairing.Run(
            new StartPairingCommand(request.PublicKey, request.OsVersion, request.ClientVersion),
            cancellationToken
        );
        return result switch
        {
            PairingStartedModel started => TypedResults.Created(
                $"{ApiRoutes.V1}{Requests}/{started.PairingId}",
                PairingResponseMapper.ToResponse(started)
            ),
            ValidationError invalid => TypedResults.ValidationProblem(ValidationProblems.From(invalid)),
            PairingCapacityError => CapacityReached(context.Response),
            null => throw new UnreachableException(),
        };
    }

    private static async Task<Results<Ok<PairingStatusResponse>, NotFound, ProblemHttpResult>> GetPairingRequest(
        Guid pairingId,
        IMediator mediator,
        [FromServices] IPairingCompensator compensator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new GetPairingStatusQuery(pairingId), cancellationToken);
        if (result is PairingProvisioningOverdue)
        {
            var compensation = await compensator.ForRequest(pairingId, cancellationToken);
            if (compensation is not PairingCompensationFinished)
                return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
            result = await mediator.Send(new GetPairingStatusQuery(pairingId), cancellationToken);
        }

        return result switch
        {
            PairingStatusModel status => TypedResults.Ok(PairingResponseMapper.ToStatusResponse(status)),
            NotFoundError => TypedResults.NotFound(),
            PairingProvisioningOverdue => TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable),
            null => throw new UnreachableException(),
        };
    }

    private static ProblemHttpResult CapacityReached(HttpResponse response)
    {
        response.Headers.RetryAfter = CapacityRetryDelay;
        return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
