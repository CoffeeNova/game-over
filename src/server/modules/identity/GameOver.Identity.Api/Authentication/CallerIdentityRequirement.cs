using Microsoft.AspNetCore.Authorization;

namespace GameOver.Identity.Api.Authentication;

internal sealed class CallerIdentityRequirement
    : AuthorizationHandler<CallerIdentityRequirement>,
        IAuthorizationRequirement
{
    public CallerIdentityRequirement(string identityType)
    {
        IdentityType = identityType;
    }

    public string IdentityType { get; }

    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        CallerIdentityRequirement requirement
    )
    {
        if (HasIdentity(context, requirement))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }

    // Every instance is a handler for every instance in the same evaluation, so the check must use the requirement
    // being handled, not this instance. Otherwise the parent instance would approve the device requirement.
    private static bool HasIdentity(AuthorizationHandlerContext context, CallerIdentityRequirement requirement) =>
        context.User.Identities.Any(identity =>
            string.Equals(identity.AuthenticationType, requirement.IdentityType, StringComparison.Ordinal)
        );
}
