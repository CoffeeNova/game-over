using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Domain;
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

        // The host's migrate command runs the migrator, and its cleanup command runs the job that delivers integration
        // events left in the outbox (ADR-0031). Saving a family-owned row outside the caller's families throws.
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

        public IServiceCollection AddRepositories<T, TContext>()
            where T : AggregateRoot
            where TContext : ModuleDbContext =>
            services
                .AddScoped<IRepository<T>, EfRepository<T, TContext>>()
                .AddScoped<IReadRepository<T>, EfReadRepository<T, TContext>>();

        // A violation of one of the unique indexes is a conflict, like a changed row version. Name only indexes that a
        // race can violate: a violation of any other index is a bug and throws.
        public IServiceCollection AddModuleCommits<TContext>(
            string moduleKey,
            params IEnumerable<string> conflictIndexes
        )
            where TContext : ModuleDbContext
        {
            string[] indexes = [.. conflictIndexes];
            return services.AddKeyedScoped<IModuleCommits>(moduleKey, (serviceProvider, key) =>
                new ModuleCommits(
                    serviceProvider.GetRequiredService<TContext>(),
                    serviceProvider.GetRequiredKeyedService<IUnitOfWork>(key),
                    indexes
                )
            );
        }
    }
}
