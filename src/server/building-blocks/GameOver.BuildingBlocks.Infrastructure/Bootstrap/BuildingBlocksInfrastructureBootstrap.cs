using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.Infrastructure.Events;
using GameOver.BuildingBlocks.Infrastructure.Http;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GameOver.BuildingBlocks.Infrastructure.Bootstrap;

public static class BuildingBlocksInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddBuildingBlocksInfrastructure()
        {
            services.TryAddSingleton(TimeProvider.System);
            services.TryAddSingleton<AuditInterceptor>();
            services.TryAddSingleton<FamilyWriteGuard>();
            services.TryAddScoped<DomainEventDispatcher>();
            services.TryAddSingleton<IIntegrationEventDispatcher, IntegrationEventDispatcher>();
            services.TryAddScoped(typeof(IOutboxStore<>), typeof(OutboxStore<>));
            services.TryAddSingleton(typeof(IOutboxDelivery<>), typeof(OutboxDelivery<>));
            return services;
        }

        public IHttpClientBuilder AddApiClient(
            string name,
            Action<HttpStandardResilienceOptions>? configureResilience = null
        )
        {
            services.TryAddSingleton<ApiHttpLogger>();
            var builder = services.AddHttpClient(name);
            builder.RemoveAllLoggers().AddLogger<ApiHttpLogger>();
            builder.AddStandardResilienceHandler(options =>
            {
                options.Retry.ShouldHandle = ApiRetryPolicy.ShouldRetry;
                configureResilience?.Invoke(options);
            });
            // The response body is buffered after the resilience pipeline returns, so only HttpClient.Timeout bounds a
            // body that stalls after the headers.
            builder.ConfigureHttpClient(
                (serviceProvider, client) =>
                    client.Timeout = serviceProvider
                        .GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>()
                        .Get($"{name}-standard")
                        .TotalRequestTimeout.Timeout
            );
            services.AddKeyedSingleton<IApiClient>(name, (serviceProvider, _) =>
                new ApiClient(serviceProvider.GetRequiredService<IHttpClientFactory>(), name)
            );
            return builder;
        }

        /// <summary>
        /// Registers a module's <see cref="DbContext"/> on the shared <see cref="NpgsqlDataSource"/> with its own schema,
        /// the module's <see cref="IUnitOfWork"/> keyed by <paramref name="moduleKey"/>, the module's
        /// <see cref="IModuleMigrator"/> for the host's <c>migrate</c> command, and an <see cref="ICleanupJob"/> that
        /// delivers integration events left in the module's outbox (ADR-0031). Every table, column, key, and index
        /// gets a snake_case name (ADR-0020). Saving a family-owned row outside the caller's families throws.
        /// </summary>
        public IServiceCollection AddModuleDbContext<TContext>(string schema, string moduleKey)
            where TContext : ModuleDbContext
        {
            services.AddCallerContext();
            services.AddDbContext<TContext>(
                (serviceProvider, options) =>
                    options
                        .UseNpgsql(serviceProvider.GetRequiredService<NpgsqlDataSource>(), npgsql =>
                            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", schema)
                        )
                        .UseSnakeCaseNamingConvention()
                        .ReplaceService<IModelCustomizer, FamilyScopeModelCustomizer>()
                        .AddInterceptors(
                            serviceProvider.GetRequiredService<FamilyWriteGuard>(),
                            serviceProvider.GetRequiredService<AuditInterceptor>()
                        )
            );
            services.AddKeyedScoped<IUnitOfWork, UnitOfWork<TContext>>(moduleKey);
            services.AddScoped<IModuleMigrator>(serviceProvider => new ModuleMigrator<TContext>(
                serviceProvider.GetRequiredService<TContext>(),
                schema
            ));
            services.AddScoped<ICleanupJob>(serviceProvider => new OutboxRetryJob<TContext>(
                serviceProvider.GetRequiredService<TContext>(),
                serviceProvider.GetRequiredService<IOutboxDelivery<TContext>>(),
                serviceProvider.GetRequiredService<TimeProvider>(),
                schema
            ));
            return services;
        }
    }
}
