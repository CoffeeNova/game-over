using System.Diagnostics;
using GameOver.BuildingBlocks.Api;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Api.Devices;
using GameOver.Devices.Api.RateLimiting;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Devices.Models;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Application.Pairing.ConfirmPairing;
using GameOver.Devices.Application.Pairing.GetPairingStatus;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Application.Pairing.PreviewPairing;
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
    private const string Pairings = "/devices/pairings";
    private const string CodeErrorText = "The code is invalid, expired, or already used.";
    private const int StartBodyLimit = 8192;
    private const string CapacityRetryAfterSeconds = "60";

    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapPairingEndpoints()
        {
            group
                .MapPost(Requests, Start)
                .AllowAnonymous()
                .WithTags(DevicesApiTags.Devices)
                .WithMetadata(new RequestSizeLimitAttribute(StartBodyLimit))
                .RequireRateLimiting(DeviceRateLimits.PairingStart)
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status429TooManyRequests)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
            group
                .MapGet($"{Requests}/{{{DeviceRateLimits.PairingIdRouteValue}:guid}}", GetStatus)
                .AllowAnonymous()
                .WithTags(DevicesApiTags.Devices)
                .RequirePairingPollLimits()
                .Produces(StatusCodes.Status429TooManyRequests);
            group
                .MapPost($"{Pairings}/preview", Preview)
                .RequireAuthorization(DeviceAccessPolicies.VerifiedParent)
                .WithTags(DevicesApiTags.Devices)
                .WithMetadata(new RequestSizeLimitAttribute(StartBodyLimit))
                .RequirePairingAttemptLimits()
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .Produces(StatusCodes.Status404NotFound)
                .Produces(StatusCodes.Status429TooManyRequests);
            group
                .MapPost(Pairings, Confirm)
                .RequireAuthorization(DeviceAccessPolicies.VerifiedParent)
                .WithTags(DevicesApiTags.Devices)
                .WithMetadata(new RequestSizeLimitAttribute(StartBodyLimit))
                .RequirePairingAttemptLimits()
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .Produces(StatusCodes.Status404NotFound)
                .Produces(StatusCodes.Status429TooManyRequests)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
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

    private static async Task<Results<Ok<PairingPreviewResponse>, ValidationProblem, NotFound>> Preview(
        PairingPreviewRequest request,
        IMediator mediator,
        IPairingAttemptLimits limits,
        ICallerContext caller,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(
            new PreviewPairingQuery(request.FamilyId, request.UserCode),
            cancellationToken
        );
        return result switch
        {
            PairingPreviewModel preview => TypedResults.Ok(PairingResponseMapper.ToResponse(preview)),
            PairingCodeError => CodeInvalid(limits, caller),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static async Task<Results<Created<DeviceResponse>, ValidationProblem, ProblemHttpResult, NotFound>> Confirm(
        ConfirmPairingRequest request,
        IMediator mediator,
        IPairingAttemptLimits limits,
        ICallerContext caller,
        CancellationToken cancellationToken
    )
    {
        var command = new ConfirmPairingCommand(request.FamilyId, request.UserCode, request.Name);
        var result = await mediator.Send(command, cancellationToken);
        return result switch
        {
            DeviceModel device => TypedResults.Created((string?)null, DeviceResponseMapper.ToResponse(device)),
            PairingCodeError => CodeInvalid(limits, caller),
            PairingCompletionFailedError failed => CompletionFailed(failed),
            ValidationError invalid => NameInvalid(invalid),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    // Counts against the failure limits: this is the one error for every code the caller may not use.
    private static ValidationProblem CodeInvalid(IPairingAttemptLimits limits, ICallerContext caller)
    {
        limits.RecordFailure(caller.RequiredParentId);
        return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["userCode"] = [CodeErrorText] });
    }

    private static ValidationProblem NameInvalid(ValidationError error) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [.. error.Errors] });

    private static ProblemHttpResult CompletionFailed(PairingCompletionFailedError failed) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            extensions: new Dictionary<string, object?> { ["remainingAttempts"] = failed.RemainingAttempts }
        );

    private static ProblemHttpResult CapacityReached(HttpResponse response)
    {
        response.Headers.RetryAfter = CapacityRetryAfterSeconds;
        return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
