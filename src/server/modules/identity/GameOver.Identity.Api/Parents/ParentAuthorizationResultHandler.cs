using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;

namespace GameOver.Identity.Api.Parents;

internal sealed class ParentAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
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
                .Problem(statusCode: StatusCodes.Status403Forbidden, type: "parent-account-required")
                .ExecuteAsync(context);
            return;
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }

    private static bool IsMissingParent(HttpContext context, PolicyAuthorizationResult result) =>
        context.User.Identity?.IsAuthenticated == true
        && result.Forbidden
        && result
            .AuthorizationFailure?.FailedRequirements.OfType<ClaimsAuthorizationRequirement>()
            .Any(requirement => requirement.ClaimType == ParentClaims.ParentId) == true;
}
