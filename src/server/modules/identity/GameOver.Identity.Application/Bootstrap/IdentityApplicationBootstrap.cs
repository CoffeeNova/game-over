using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Identity.Application.Bootstrap;

public static class IdentityApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        // Mediator handlers are registered by the host's generated mediator; nothing else is needed yet.
        public IServiceCollection AddIdentityApplication() => services;
    }
}
