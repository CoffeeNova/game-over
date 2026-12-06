using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Security.Application.Bootstrap;

public static class SecurityApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSecurityApplication() => services;
    }
}
