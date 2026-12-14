using System.Diagnostics;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application;
using GameOver.Families.Application.Families.CreateFamily;
using GameOver.Families.Application.Families.GetFamily;
using GameOver.Families.Application.Families.ListFamilies;
using GameOver.Families.Application.Families.Models;
using GameOver.Shared.Contracts.Families;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Families.Api.Families;

internal static class FamilyEndpoints
{
    private const string Tag = "Families";
    internal const string ApiRoutePrefix = "/api/v1";

    private const string FamiliesRoute = $"{ApiRoutePrefix}/families";

    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapFamilyEndpoints()
        {
            group
                .MapPost("/families", Create)
                .RequireAuthorization(FamilyPolicies.VerifiedParent)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .WithTags(Tag);
            group
                .MapGet("/families", List)
                .RequireAuthorization(FamilyPolicies.ParentAccount)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .WithTags(Tag);
            group
                .MapGet("/families/{familyId:guid}", Get)
                .RequireAuthorization(FamilyPolicies.ParentAccount)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .WithTags(Tag);
            return group;
        }
    }

    private static async Task<Results<Created<FamilyResponse>, ValidationProblem, ProblemHttpResult>> Create(
        CreateFamilyRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new CreateFamilyCommand(request.Name, request.TimeZone), cancellationToken);
        return result switch
        {
            FamilyModel family => TypedResults.Created($"{FamiliesRoute}/{family.Id}", ToResponse(family)),
            ValidationError error => TypedResults.ValidationProblem(ToProblems(error)),
            ConflictError => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict),
            null => throw new UnreachableException(),
        };
    }

    private static async Task<Ok<IReadOnlyList<FamilySummaryResponse>>> List(
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var families = await mediator.Send(new ListFamiliesQuery(), cancellationToken);
        return TypedResults.Ok<IReadOnlyList<FamilySummaryResponse>>([
            .. families.Select(FamilyResponseMapper.ToResponse),
        ]);
    }

    private static async Task<Results<Ok<FamilyResponse>, NotFound>> Get(
        Guid familyId,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new GetFamilyQuery(familyId), cancellationToken);
        return result switch
        {
            FamilyModel family => TypedResults.Ok(ToResponse(family)),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static FamilyResponse ToResponse(FamilyModel family) => FamilyResponseMapper.ToResponse(family, []);

    private static Dictionary<string, string[]> ToProblems(ValidationError error) =>
        new() { [string.Empty] = [.. error.Errors] };
}
