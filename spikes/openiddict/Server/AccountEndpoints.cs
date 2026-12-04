using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace OpenIddictSpike.Server;

public static class AccountEndpoints
{
    extension(IEndpointRouteBuilder app)
    {
        public void MapAccountEndpoints()
        {
            app.MapGet("/account/login", (HttpContext context, IAntiforgery antiforgery, string? returnUrl) =>
                HtmlPages.Login(antiforgery.GetAndStoreTokens(context), LocalOrRoot(returnUrl), failed: false)
            );

            app.MapPost("/account/login", SignIn).DisableAntiforgery();
        }
    }

    private static async Task<IResult> SignIn(
        HttpContext context,
        IAntiforgery antiforgery,
        SignInManager<IdentityUser> signInManager
    )
    {
        await antiforgery.ValidateRequestAsync(context);
        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        var returnUrl = LocalOrRoot(form["returnUrl"]);

        var result = await signInManager.PasswordSignInAsync(
            form["email"].ToString(),
            form["password"].ToString(),
            isPersistent: false,
            lockoutOnFailure: true
        );
        return result.Succeeded
            ? Results.LocalRedirect(returnUrl)
            : HtmlPages.Login(antiforgery.GetAndStoreTokens(context), returnUrl, failed: true);
    }

    /// <summary>Only local paths are accepted as a return URL (no open redirect).</summary>
    private static string LocalOrRoot(string? returnUrl) =>
        returnUrl is ['/', not '/' and not '\\', ..] or "/" ? returnUrl : "/";
}
