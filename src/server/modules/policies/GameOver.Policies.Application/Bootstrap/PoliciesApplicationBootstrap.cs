using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Policies.Application.Bootstrap;

public static class PoliciesApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddPoliciesApplication() => services;
    }
}
