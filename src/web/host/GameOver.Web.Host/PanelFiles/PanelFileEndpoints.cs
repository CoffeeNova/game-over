using GameOver.Web.Host.Csrf;
using Microsoft.Net.Http.Headers;

namespace GameOver.Web.Host.PanelFiles;

internal static class PanelFileEndpoints
{
    private const string IndexFile = "index.html";

    extension(IEndpointRouteBuilder endpoints)
    {
        public void MapPanelFiles()
        {
            // On a group, so that the check also reaches the endpoint that a development build adds for new files.
            var files = endpoints.MapGroup(string.Empty).RequireCsrf(CsrfCheck.None);
            files.MapStaticAssets();
            files.MapFallbackToFile(IndexFile, NoCache());
        }
    }

    // The page names the panel's scripts, so a browser must ask for a new version after every deploy.
    private static StaticFileOptions NoCache() =>
        new()
        {
            OnPrepareResponse = context => context.Context.Response.Headers[HeaderNames.CacheControl] = "no-cache",
        };
}
