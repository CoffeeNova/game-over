using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Windows.Infrastructure.Bootstrap;

public static class WindowsInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddWindowsInfrastructure() => services;
    }
}
