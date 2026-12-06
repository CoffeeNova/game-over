using GameOver.Notifications.Application.Bootstrap;
using GameOver.Notifications.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Notifications.Api.Bootstrap;

/// <summary>
/// Registration entry point of the Notifications module, called by the host.
/// </summary>
public static class NotificationsModuleBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddNotificationsModule() =>
            services.AddNotificationsApplication().AddNotificationsInfrastructure();
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapNotificationsEndpoints() => endpoints;
    }
}
