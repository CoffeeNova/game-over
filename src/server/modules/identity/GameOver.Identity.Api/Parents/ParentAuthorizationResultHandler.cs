using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;

namespace GameOver.Identity.Api.Parents;

// ASP.NET Core resolves one IAuthorizationMiddlewareResultHandler for the whole application. The Identity module owns
// it while it is the only module with such a policy; a second module needs it moved to GameOver.BuildingBlocks.Api.
internal sealed class ParentAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private const string ParentAccountRequired = "parent-account-required";

    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult
    )
    {
        if (IsMissingParent(context, authorizeResult))
        {
            await Results
                .Problem(statusCode: StatusCodes.Status403Forbidden, type: ParentAccountRequired)
                .ExecuteAsync(context);
            return;
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }

    private static bool IsMissingParent(HttpContext context, PolicyAuthorizationResult result) =>
        context.User.Identity?.IsAuthenticated == true
        && context.User.Identities.Any(identity =>
            string.Equals(identity.AuthenticationType, ParentClaims.IdentityType, StringComparison.Ordinal)
        )
        && result.Forbidden
        && result
            .AuthorizationFailure?.FailedRequirements.OfType<ClaimsAuthorizationRequirement>()
            .Any(requirement => requirement.ClaimType == ParentClaims.ParentId) == true;
}
