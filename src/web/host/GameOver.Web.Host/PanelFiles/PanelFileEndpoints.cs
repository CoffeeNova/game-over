using Microsoft.Net.Http.Headers;

namespace GameOver.Web.Host.PanelFiles;

internal static class PanelFileEndpoints
{
    private const string IndexFile = "index.html";

    // A build, unlike a publish, adds its own fallback to the static asset endpoints. With the default order the two
    // are ambiguous, so this one goes first.
    private const int FallbackOrder = int.MaxValue - 1;

    extension(IEndpointRouteBuilder endpoints)
    {
        public void MapPanelFiles()
        {
            endpoints.MapStaticAssets();
            endpoints.MapFallbackToFile(IndexFile, NoCache()).WithOrder(FallbackOrder);
        }
    }

    // The page names the panel's scripts, so a browser must ask for a new version after every deploy.
    private static StaticFileOptions NoCache() =>
        new()
        {
            OnPrepareResponse = context => context.Context.Response.Headers[HeaderNames.CacheControl] = "no-cache",
        };
}
