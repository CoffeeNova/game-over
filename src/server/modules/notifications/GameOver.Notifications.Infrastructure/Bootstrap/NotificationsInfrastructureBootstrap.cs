using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Notifications.Application;
using GameOver.Notifications.Application.Email;
using GameOver.Notifications.Infrastructure.Email;
using GameOver.Notifications.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Notifications.Infrastructure.Bootstrap;

public static class NotificationsInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddNotificationsInfrastructure()
        {
            services
                .AddOptions<SmtpOptions>()
                .BindConfiguration(SmtpOptions.SectionName)
                .ValidateDataAnnotations()
                .ValidateOnStart();
            services.AddSingleton<IEmailTransport, MailKitEmailTransport>();
            return services.AddModuleDbContext<NotificationsDbContext>(
                NotificationsDbContext.Schema,
                NotificationsModule.Key
            );
        }
    }
}
