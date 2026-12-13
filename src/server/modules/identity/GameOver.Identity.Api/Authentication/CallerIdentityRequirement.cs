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
        if (HasIdentity(context))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }

    private bool HasIdentity(AuthorizationHandlerContext context) =>
        context.User.Identities.Any(identity =>
            string.Equals(identity.AuthenticationType, IdentityType, StringComparison.Ordinal)
        );
}
