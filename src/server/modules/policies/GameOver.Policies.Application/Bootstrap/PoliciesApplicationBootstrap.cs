using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Families.Contracts.Children;
using GameOver.Policies.Application.Limits.RemovePolicy;
using GameOver.Policies.Application.Limits.ResetUnlinkedDevice;
using GameOver.Policies.Application.Limits.SavePolicy;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Policies.Application.Bootstrap;

public static class PoliciesApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddPoliciesApplication() =>
            services
                .AddScoped<IPolicyRemoval, RemovePolicyHandler>()
                .AddScoped<IUnlinkedDeviceReset, ResetUnlinkedDeviceHandler>()
                .AddScoped<ISavedPolicyCheck, SavedPolicyCheck>()
                .AddIntegrationEventHandler<ChildAccountUnmapped, ResetUnlinkedDeviceHandler>()
                .AddIntegrationEventHandler<ChildProfileRemoved, RemovePolicyHandler>();
    }
}
