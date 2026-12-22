using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.Families.Application.Callers;
using GameOver.Families.Application.Children;
using GameOver.Families.Application.Children.RemoveChild;
using GameOver.Families.Contracts.Callers;
using GameOver.Families.Contracts.Children;
using GameOver.Families.Domain.Children;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Families.Application.Bootstrap;

public static class FamiliesApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddFamiliesApplication() =>
            services
                .AddScoped<ICallerResolver, CallerResolver>()
                .AddScoped<IChildProfiles, ChildProfiles>()
                .AddDomainEventHandler<ChildProfileRemovedDomainEvent, ChildProfileRemovedHandler>();
    }
}
