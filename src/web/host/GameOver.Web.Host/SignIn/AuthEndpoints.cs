using GameOver.Web.Host.Csrf;

namespace GameOver.Web.Host.SignIn;

internal static class AuthEndpoints
{
    public const string PathPrefix = "/auth";

    extension(IEndpointRouteBuilder endpoints)
    {
        public void MapAuthEndpoints()
        {
            // Without this the panel's page would answer a mistyped address.
            endpoints
                .Map($"{PathPrefix}/{{**rest}}", () => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound))
                .RequireCsrf(CsrfCheck.Header);
        }
    }
}
