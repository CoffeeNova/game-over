using System.Diagnostics;
using GameOver.BuildingBlocks.Api;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Policies.Application;
using GameOver.Policies.Application.Limits;
using GameOver.Policies.Application.Limits.GetPolicy;
using GameOver.Policies.Application.Limits.Models;
using GameOver.Policies.Application.Limits.SavePolicy;
using GameOver.Shared.Contracts.Policies;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Policies.Api.Limits;

internal static class PolicyEndpoints
{
    private const string PolicyRoute = "/children/{childId:guid}/policy";
    private const string IfMatch = "If-Match";

    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapPolicyEndpoints()
        {
            AddMetadata(group.MapGet(PolicyRoute, Get));
            AddMetadata(group.MapPut(PolicyRoute, Save))
                .ProducesProblem(StatusCodes.Status412PreconditionFailed)
                .ProducesProblem(StatusCodes.Status428PreconditionRequired);
            return group;
        }
    }

    private static RouteHandlerBuilder AddMetadata(RouteHandlerBuilder route) =>
        route
            .RequireAuthorization(PolicyAccessPolicies.ParentAccount)
            .WithTags("Policies")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<ChildPolicyResponse>, NotFound>> Get(
        Guid childId,
        HttpResponse response,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new GetPolicyQuery(childId), cancellationToken);
        return result switch
        {
            ChildPolicyModel model => Ok(response, model),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static async Task<Results<Ok<ChildPolicyResponse>, ValidationProblem, NotFound, ProblemHttpResult>> Save(
        Guid childId,
        [FromHeader(Name = IfMatch)] string? ifMatch,
        ChildPolicyRequest request,
        HttpResponse response,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        // The JSON reader accepts a null item, and built-in validation skips it.
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract : a JSON array can hold null
        if (request.Devices.Any(device => device is null))
            return Invalid("devices", "A device must not be null.");

        var header = IfMatchHeader.Parse(ifMatch);
        if (header.Value is MissingIfMatchError)
            return TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired);
        if (header.Value is not ExpectedTags expected)
            return Invalid(IfMatch, "If-Match must be a list of entity tags.");

        var result = await mediator.Send(Command(childId, expected, request), cancellationToken);
        return result switch
        {
            ChildPolicyModel model => Ok(response, model),
            ValidationError error => TypedResults.ValidationProblem(ValidationProblems.From(error)),
            NotFoundError => TypedResults.NotFound(),
            PolicyChangedError => TypedResults.Problem(statusCode: StatusCodes.Status412PreconditionFailed),
            null => throw new UnreachableException(),
        };
    }

    private static SavePolicyCommand Command(Guid childId, ExpectedTags expected, ChildPolicyRequest request) =>
        new(
            childId,
            expected.Tags,
            PolicyRequestMapper.ToLimits(request.Shared),
            [.. request.Devices.Select(PolicyRequestMapper.ToDeviceLimits)]
        );

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static Ok<ChildPolicyResponse> Ok(HttpResponse response, ChildPolicyModel model)
    {
        response.Headers.ETag = $"\"{model.Tag}\"";
        return TypedResults.Ok(PolicyResponseMapper.ToResponse(model));
    }
}
