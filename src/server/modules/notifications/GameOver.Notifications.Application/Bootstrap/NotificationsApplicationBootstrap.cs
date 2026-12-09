using GameOver.Notifications.Application.Email;
using GameOver.Notifications.Contracts.Email;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Notifications.Application.Bootstrap;

public static class NotificationsApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddNotificationsApplication()
        {
            services.AddSingleton<EmailQueue>();
            services.AddSingleton<IEmailNotifications>(serviceProvider =>
                serviceProvider.GetRequiredService<EmailQueue>()
            );
            services.AddHostedService<EmailSenderWorker>();
            return services;
        }
    }
}
