using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Contracts;
using GameOver.BuildingBlocks.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GameOver.BuildingBlocks.Application.Bootstrap;

public static class BuildingBlocksApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers one caller context per scope, readable and writable through the same instance.
        /// </summary>
        public IServiceCollection AddCallerContext()
        {
            services.TryAddScoped<ICallerContext, CallerContext>();
            services.TryAddScoped<ICallerContextWriter>(provider =>
                (ICallerContextWriter)provider.GetRequiredService<ICallerContext>()
            );
            return services;
        }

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

        public IServiceCollection AddIntegrationEventHandler<TEvent, THandler>()
            where TEvent : IIntegrationEvent
            where THandler : class, IIntegrationEventHandler<TEvent> =>
            services.AddScoped<IIntegrationEventHandler<TEvent>, THandler>();
    }
}
