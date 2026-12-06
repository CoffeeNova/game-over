using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Windows.Application.Bootstrap;

public static class WindowsApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddWindowsApplication() => services;
    }
}
