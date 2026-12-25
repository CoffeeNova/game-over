using GameOver.Identity.Contracts;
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
    private const string EmailVerificationRequired = "email-verification-required";

    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult
    )
    {
        var problemType = ProblemType(context, authorizeResult);
        if (problemType is not null)
        {
            await Results.Problem(statusCode: StatusCodes.Status403Forbidden, type: problemType).ExecuteAsync(context);
            return;
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }

    // A missing account takes precedence over an unverified email.
    private static string? ProblemType(HttpContext context, PolicyAuthorizationResult result)
    {
        if (!IsForbiddenParent(context, result))
            return null;

        var failed = result.AuthorizationFailure?.FailedRequirements.OfType<ClaimsAuthorizationRequirement>().ToList();
        if (failed is null)
            return null;
        if (failed.Any(requirement => requirement.ClaimType == ParentClaims.ParentId))
            return ParentAccountRequired;

        return failed.Any(requirement => requirement.ClaimType == ParentClaims.EmailVerified)
            ? EmailVerificationRequired
            : null;
    }

    private static bool IsForbiddenParent(HttpContext context, PolicyAuthorizationResult result) =>
        context.User.Identity?.IsAuthenticated == true
        && context.User.CallerIdentity(ParentClaims.IdentityType) is not null
        && result.Forbidden;
}
