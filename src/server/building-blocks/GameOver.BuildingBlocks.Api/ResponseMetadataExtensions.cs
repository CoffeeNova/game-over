using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace GameOver.BuildingBlocks.Api;

public static class ResponseMetadataExtensions
{
    extension(RouteHandlerBuilder route)
    {
        public RouteHandlerBuilder ProducesAuthErrors() =>
            route.Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status403Forbidden);
    }
}
