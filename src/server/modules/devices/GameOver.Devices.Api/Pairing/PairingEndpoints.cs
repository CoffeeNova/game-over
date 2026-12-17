using System.Diagnostics;
using GameOver.BuildingBlocks.Api;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Api.RateLimiting;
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
    private const int StartBodyLimit = 8192;
    private const string CapacityRetryAfterSeconds = "60";

    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapPairingEndpoints()
        {
            group
                .MapPost(Requests, Start)
                .AllowAnonymous()
                .WithTags("Devices")
                .WithMetadata(new RequestSizeLimitAttribute(StartBodyLimit))
                .RequireRateLimiting(DeviceRateLimits.PairingStart)
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status429TooManyRequests)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
            group
                .MapGet($"{Requests}/{{pairingId:guid}}", GetStatus)
                .AllowAnonymous()
                .WithTags("Devices")
                .RequirePairingPollLimits()
                .Produces(StatusCodes.Status429TooManyRequests);
            return group;
        }
    }

    private static async Task<Results<Created<PairingRequestResponse>, ValidationProblem, ProblemHttpResult>> Start(
        StartPairingRequest request,
        IMediator mediator,
        HttpResponse response,
        CancellationToken cancellationToken
    )
    {
        var command = new StartPairingCommand(request.PublicKey, request.OsVersion, request.ClientVersion);
        var result = await mediator.Send(command, cancellationToken);
        return result switch
        {
            PairingStartedModel started => TypedResults.Created(
                $"{ApiRoutes.V1}{Requests}/{started.PairingId}",
                PairingResponseMapper.ToResponse(started)
            ),
            ValidationError invalid => TypedResults.ValidationProblem(ValidationProblems.From(invalid)),
            PairingCapacityError => CapacityReached(response),
            null => throw new UnreachableException(),
        };
    }

    // The pairing ID stays the first parameter: the per-pairing poll limit reads it by position.
    private static async Task<Results<Ok<PairingStatusResponse>, NotFound>> GetStatus(
        Guid pairingId,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new GetPairingStatusQuery(pairingId), cancellationToken);
        return result switch
        {
            PairingStatusModel status => TypedResults.Ok(PairingResponseMapper.ToStatusResponse(status)),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static ProblemHttpResult CapacityReached(HttpResponse response)
    {
        response.Headers.RetryAfter = CapacityRetryAfterSeconds;
        return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
