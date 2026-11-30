using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Realtime.Application.Bootstrap;

public static class RealtimeApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddRealtimeApplication() => services;
    }
}
