using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Identity.Application.Bootstrap;

public static class IdentityApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddIdentityApplication() => services;
    }
}
