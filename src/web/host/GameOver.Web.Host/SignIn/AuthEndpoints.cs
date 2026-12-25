using System.Security.Claims;
using GameOver.Shared.Contracts.Panel;
using GameOver.Web.Host.Configuration;
using GameOver.Web.Host.Csrf;
using GameOver.Web.Host.Provider;
using GameOver.Web.Host.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GameOver.Web.Host.SignIn;

internal static class AuthEndpoints
{
    public const string PathPrefix = "/auth";

    extension(IEndpointRouteBuilder endpoints)
    {
        public void MapAuthEndpoints()
        {
            var auth = endpoints.MapGroup(PathPrefix);

            auth.MapGet("/login", SignIn).RequireCsrf(CsrfCheck.None);
            auth.MapGet("/user", GetUser).RequireCsrf(CsrfCheck.Header).RequireAuthorization(SessionPolicy.Name);

            auth.MapPost("/logout", SignOutEndpoint.SignOut)
                .RequireCsrf(CsrfCheck.Origin)
                .WithMetadata(new WithoutRenewalMetadata());

            // Without this the panel's page would answer a mistyped address.
            auth.Map("/{**rest}", () => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound))
                .RequireCsrf(CsrfCheck.Header);
        }
    }

    private static async Task SignIn(
        string? returnUrl,
        HttpContext context,
        IProviderDiscovery discovery,
        CancellationToken cancellationToken
    )
    {
        if (!await discovery.IsAvailable(cancellationToken))
        {
            context.Response.Redirect(PanelPages.SignInFailed);
            return;
        }

        var properties = new AuthenticationProperties { RedirectUri = ReturnAddress.Normalize(returnUrl) };
        await context.ChallengeAsync(AuthenticationSchemes.OpenIdConnect, properties);
    }

    private static Ok<SignedInParentResponse> GetUser(ClaimsPrincipal user) =>
        TypedResults.Ok(new SignedInParentResponse(user.FindFirstValue(SessionClaims.GivenName)));
}
