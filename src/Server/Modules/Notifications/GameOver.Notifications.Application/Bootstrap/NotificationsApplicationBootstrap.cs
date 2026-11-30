using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Notifications.Application.Bootstrap;

public static class NotificationsApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddNotificationsApplication() => services;
    }
}
