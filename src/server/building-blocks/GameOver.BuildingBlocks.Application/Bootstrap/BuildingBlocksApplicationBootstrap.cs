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

        /// <summary>
        /// Maps a domain event to the integration event that is stored with the change and delivered after the commit.
        /// Stored events are found by <paramref name="name"/>, so it must not change while undelivered ones can exist.
        /// </summary>
        /// <exception cref="InvalidOperationException">The name or the domain event is already declared.</exception>
        public IServiceCollection AddIntegrationEvent<TDomainEvent, TEvent>(string name, Func<TDomainEvent, TEvent> map)
            where TDomainEvent : IDomainEvent
            where TEvent : IIntegrationEvent
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(map);
            var declared = DeclaredEvents(services);
            if (declared.Any(declaration => declaration.Name == name))
                throw new InvalidOperationException($"The integration event name {name} is already declared.");
            if (declared.Any(declaration => declaration.DomainEventType == typeof(TDomainEvent)))
                throw new InvalidOperationException($"{typeof(TDomainEvent).Name} is already mapped.");

            return services.AddSingleton<IIntegrationEventDeclaration>(
                new IntegrationEventDeclaration<TDomainEvent, TEvent>(name, map)
            );
        }

        public IServiceCollection AddIntegrationEventHandler<TEvent, THandler>()
            where TEvent : IIntegrationEvent
            where THandler : class, IIntegrationEventHandler<TEvent> =>
            services
                .AddScoped<IIntegrationEventHandler<TEvent>, THandler>()
                .AddKeyedScoped<IIntegrationEventHandler<TEvent>, THandler>(typeof(THandler))
                .AddKeyedSingleton<IIntegrationEventSubscription>(
                    typeof(TEvent),
                    new IntegrationEventSubscription<TEvent, THandler>()
                );
    }

    private static List<IIntegrationEventDeclaration> DeclaredEvents(IServiceCollection services) =>
        [
            .. services
                .Where(service => service.ServiceType == typeof(IIntegrationEventDeclaration))
                .Select(service => service.ImplementationInstance)
                .OfType<IIntegrationEventDeclaration>(),
        ];
}
