using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Notifications.Application;
using GameOver.Notifications.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Notifications.Infrastructure.Bootstrap;

public static class NotificationsInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddNotificationsInfrastructure() =>
            services.AddModuleDbContext<NotificationsDbContext>(NotificationsDbContext.Schema, NotificationsModule.Key);
    }
}
