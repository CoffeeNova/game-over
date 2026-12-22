using GameOver.Devices.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace GameOver.Devices.Api;

internal static class ParentRouteExtensions
{
    extension(RouteHandlerBuilder route)
    {
        public RouteHandlerBuilder RequireParentAccount() =>
            route
                .RequireAuthorization(DeviceAccessPolicies.ParentAccount)
                .WithTags(DevicesApiTags.Devices)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .Produces(StatusCodes.Status404NotFound);
    }
}
