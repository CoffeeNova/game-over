using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.Identity.Application.Verification;
using GameOver.Identity.Domain.Verification;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Identity.Application.Bootstrap;

public static class IdentityApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddIdentityApplication()
        {
            services.AddScoped<IEmailLimits, EmailLimits>();
            services.AddDomainEventHandler<VerificationEmailRequested, VerificationEmailRequestedHandler>();
            services.AddDomainEventHandler<AccountExistsNoticeRequested, AccountExistsNoticeRequestedHandler>();
            return services;
        }
    }
}
