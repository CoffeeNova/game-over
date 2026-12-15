using System.Diagnostics;
using GameOver.BuildingBlocks.Api;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application;
using GameOver.Families.Application.Children.AddChild;
using GameOver.Families.Application.Children.GetChild;
using GameOver.Families.Application.Children.Models;
using GameOver.Families.Application.Children.RemoveChild;
using GameOver.Families.Application.Children.UpdateChild;
using GameOver.Shared.Contracts.Families;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Families.Api.Children;

internal static class ChildEndpoints
{
    private const string ChildRoute = "/{childId:guid}";
    private const string ChildrenSegment = "/children";

    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapChildEndpoints()
        {
            var children = group
                .MapGroup($"{FamilyRoutes.Family}{ChildrenSegment}")
                .RequireAuthorization(FamilyPolicies.ParentAccount)
                .WithTags("Children");
            AddResponseMetadata(children.MapPost("", Create));
            AddResponseMetadata(children.MapGet(ChildRoute, Get));
            AddResponseMetadata(children.MapPut(ChildRoute, Update));
            AddResponseMetadata(children.MapDelete(ChildRoute, Remove));
            return group;
        }
    }

    private static void AddResponseMetadata(RouteHandlerBuilder route) =>
        route
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

    private static async Task<Results<Created<ChildProfileResponse>, ValidationProblem, NotFound>> Create(
        Guid familyId,
        ChildProfileRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(
            new AddChildCommand(familyId, request.DisplayName, request.Avatar),
            cancellationToken
        );
        return result switch
        {
            ChildProfileModel child => TypedResults.Created(
                $"{ApiRoutes.V1}{FamilyRoutes.Families}/{familyId}{ChildrenSegment}/{child.Id}",
                ChildResponseMapper.ToResponse(child)
            ),
            ValidationError error => TypedResults.ValidationProblem(ValidationProblems.From(error)),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static async Task<Results<Ok<ChildProfileResponse>, NotFound>> Get(
        Guid familyId,
        Guid childId,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new GetChildQuery(familyId, childId), cancellationToken);
        return result switch
        {
            ChildProfileModel child => TypedResults.Ok(ChildResponseMapper.ToResponse(child)),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static async Task<Results<Ok<ChildProfileResponse>, ValidationProblem, NotFound>> Update(
        Guid familyId,
        Guid childId,
        ChildProfileRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var command = new UpdateChildCommand(familyId, childId, request.DisplayName, request.Avatar);
        var result = await mediator.Send(command, cancellationToken);
        return result switch
        {
            ChildProfileModel child => TypedResults.Ok(ChildResponseMapper.ToResponse(child)),
            ValidationError error => TypedResults.ValidationProblem(ValidationProblems.From(error)),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static async Task<Results<NoContent, NotFound>> Remove(
        Guid familyId,
        Guid childId,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new RemoveChildCommand(familyId, childId), cancellationToken);
        return result switch
        {
            ChildRemoved => TypedResults.NoContent(),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }
}
