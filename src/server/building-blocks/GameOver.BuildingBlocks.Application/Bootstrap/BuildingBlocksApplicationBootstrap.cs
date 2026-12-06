using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GameOver.BuildingBlocks.Application.Bootstrap;

public static class BuildingBlocksApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers a domain event handler and the typed invoker for its event, so dispatch needs no reflection.
        /// </summary>
        public IServiceCollection AddDomainEventHandler<TEvent, THandler>()
            where TEvent : IDomainEvent
            where THandler : class, IDomainEventHandler<TEvent>
        {
            services.AddScoped<IDomainEventHandler<TEvent>, THandler>();
            services.TryAddKeyedScoped<IDomainEventInvoker, DomainEventInvoker<TEvent>>(typeof(TEvent));
            return services;
        }
    }
}
