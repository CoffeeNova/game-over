using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Families.Contracts.Children;
using GameOver.Policies.Application.Limits.RemovePolicy;
using GameOver.Policies.Application.Limits.ResetUnlinkedDevice;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Policies.Application.Bootstrap;

public static class PoliciesApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddPoliciesApplication() =>
            services
                .AddIntegrationEventHandler<ChildAccountUnmapped, ResetUnlinkedDeviceHandler>()
                .AddIntegrationEventHandler<ChildProfileRemoved, RemovePolicyHandler>();
    }
}
