using System.Diagnostics;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Policies.Application;
using GameOver.Policies.Application.Limits.GetPolicy;
using GameOver.Policies.Application.Limits.Models;
using GameOver.Shared.Contracts.Policies;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Policies.Api.Limits;

internal static class PolicyEndpoints
{
    private const string PolicyRoute = "/children/{childId:guid}/policy";

    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapPolicyEndpoints()
        {
            AddMetadata(group.MapGet(PolicyRoute, Get));
            return group;
        }
    }

    private static void AddMetadata(RouteHandlerBuilder route) =>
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

    private static Ok<ChildPolicyResponse> Ok(HttpResponse response, ChildPolicyModel model)
    {
        response.Headers.ETag = $"\"{model.Tag}\"";
        return TypedResults.Ok(PolicyResponseMapper.ToResponse(model));
    }
}
