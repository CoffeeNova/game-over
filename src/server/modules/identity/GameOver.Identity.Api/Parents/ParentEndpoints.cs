using System.Security.Claims;
using GameOver.Identity.Api.Authentication;
using GameOver.Identity.Application.Parents.CreateParent;
using GameOver.Identity.Application.Parents.ListParentProfiles;
using GameOver.Identity.Contracts;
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

    private static async Task<Results<Ok<ParentResponse>, NotFound>> GetCurrent(
        ClaimsPrincipal principal,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        if (principal.ParentId is not { } id)
            return TypedResults.NotFound();

        var profiles = await mediator.Send(new ListParentProfilesQuery([id]), cancellationToken);
        var login = profiles.SingleOrDefault()?.Login;
        return TypedResults.Ok(new ParentResponse(id, principal.IsEmailVerified, login));
    }

    private static async Task<Results<Ok<ParentResponse>, Created<ParentResponse>>> Create(
        ClaimsPrincipal principal,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var account = principal.ToProviderAccount()
            ?? throw new InvalidOperationException("Token issuer or subject is missing.");
        var command = new CreateParentCommand(account, principal.VerifiedEmail, GivenName(principal));
        var result = await mediator.Send(command, cancellationToken);
        var response = new ParentResponse(result.ParentId, principal.IsEmailVerified, result.Login);
        return result.Created ? TypedResults.Created(Me, response) : TypedResults.Ok(response);
    }

    private static string? GivenName(ClaimsPrincipal principal) =>
        principal.CallerIdentity(ParentClaims.IdentityType)?.FindFirst(ParentClaims.GivenName)?.Value;
}
