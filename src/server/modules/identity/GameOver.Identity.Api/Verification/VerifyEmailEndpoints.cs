using System.Diagnostics;
using GameOver.Identity.Application.Verification.ConfirmEmail;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Identity.Api.Verification;

internal static class VerifyEmailEndpoints
{
    public const string Route = "/verify-email";

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapVerifyEmailEndpoints()
        {
            var page = endpoints.MapGroup(Route).AllowAnonymous().ExcludeFromDescription();
            page.MapGet(string.Empty, ShowConfirm);
            // No antiforgery token: the form carries no ambient credential such as a cookie for a forged request to
            // ride on, and the token in the form is itself the secret. Antiforgery would also need a persisted key
            // ring, which the API does not have yet (E02-F05-S02).
            page.MapPost(string.Empty, Confirm).DisableAntiforgery();
            return endpoints;
        }
    }

    // Changes nothing and does not look at the token, so a mail scanner that opens the link cannot use it up.
    private static RazorComponentResult<VerifyEmailPage> ShowConfirm([FromQuery] string? token) =>
        Render(VerifyEmailState.Confirm, token);

    private static async Task<RazorComponentResult<VerifyEmailPage>> Confirm(
        [FromForm] string? token,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new ConfirmEmailCommand(token ?? string.Empty), cancellationToken);
        var state = result switch
        {
            EmailConfirmed => VerifyEmailState.Verified,
            VerificationLinkInvalidError => VerifyEmailState.Invalid,
            null => throw new UnreachableException(),
        };
        return Render(state, null);
    }

    private static RazorComponentResult<VerifyEmailPage> Render(VerifyEmailState state, string? token) =>
        new RazorComponentResult<VerifyEmailPage>(
            new Dictionary<string, object?>
            {
                [nameof(VerifyEmailPage.State)] = state,
                [nameof(VerifyEmailPage.Token)] = token,
            }
        );
}
