using System.Security.Claims;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Application.Parents.CreateParent;
using GameOver.Identity.Contracts.Parents;
using GameOver.Shared.Contracts.Identity.Parents;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Identity.Api.Parents;

internal static class ParentEndpoints
{
    private const string Tag = "Parents";
    private const string Me = "/api/v1/parents/me";

    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapParentEndpoints()
        {
            group
                .MapGet("/parents/me", GetCurrent)
                .RequireAuthorization(ParentPolicies.ParentToken)
                .Produces(StatusCodes.Status401Unauthorized)
                .WithTags(Tag);
            group
                .MapPost("/parents", Create)
                .RequireAuthorization(ParentPolicies.ParentToken)
                .Produces(StatusCodes.Status401Unauthorized)
                .WithTags(Tag);
            return group;
        }
    }

    private static Results<Ok<ParentResponse>, NotFound> GetCurrent(ClaimsPrincipal principal) =>
        principal.ParentId is { } id
            ? TypedResults.Ok(new ParentResponse(id, principal.IsEmailVerified))
            : TypedResults.NotFound();

    private static async Task<Results<Ok<ParentResponse>, Created<ParentResponse>>> Create(
        ClaimsPrincipal principal,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var issuer = principal.FindFirst("iss")?.Value
            ?? throw new InvalidOperationException("Token issuer is missing.");
        var subject = principal.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("Token subject is missing.");
        var result = await mediator.Send(
            new CreateParentCommand(new ProviderAccount(issuer, subject), principal.VerifiedEmail),
            cancellationToken
        );
        var response = new ParentResponse(result.ParentId, principal.IsEmailVerified);
        return result.Created ? TypedResults.Created(Me, response) : TypedResults.Ok(response);
    }
}
