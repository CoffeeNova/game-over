using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Usage.Application.Bootstrap;

public static class UsageApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddUsageApplication() => services;
    }
}
