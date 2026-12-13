using GameOver.Families.Application.Callers;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Families.Application.Bootstrap;

public static class FamiliesApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddFamiliesApplication() => services.AddScoped<ICallerResolver, CallerResolver>();
    }
}
