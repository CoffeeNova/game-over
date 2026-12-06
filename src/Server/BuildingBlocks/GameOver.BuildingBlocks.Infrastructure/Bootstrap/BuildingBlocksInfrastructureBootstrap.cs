using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
            services.TryAddScoped<DomainEventDispatcher>();
            return services;
        }

        /// <summary>
        /// Registers a module's <see cref="DbContext"/> on the shared <see cref="NpgsqlDataSource"/> with its own schema,
        /// the module's <see cref="IUnitOfWork"/> keyed by <paramref name="moduleKey"/>, and the module's
        /// <see cref="IModuleMigrator"/> for the host's <c>migrate</c> command. Every table, column, key, and index
        /// gets a snake_case name (ADR-0020).
        /// </summary>
        public IServiceCollection AddModuleDbContext<TContext>(string schema, string moduleKey)
            where TContext : DbContext
        {
            services.AddDbContext<TContext>(
                (serviceProvider, options) =>
                    options
                        .UseNpgsql(serviceProvider.GetRequiredService<NpgsqlDataSource>(), npgsql =>
                            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", schema)
                        )
                        .UseSnakeCaseNamingConvention()
                        .ReplaceService<IModelCustomizer, SnakeCaseModelCustomizer>()
                        .AddInterceptors(serviceProvider.GetRequiredService<AuditInterceptor>())
            );
            services.AddKeyedScoped<IUnitOfWork, UnitOfWork<TContext>>(moduleKey);
            services.AddScoped<IModuleMigrator>(serviceProvider => new ModuleMigrator<TContext>(
                serviceProvider.GetRequiredService<TContext>(),
                schema
            ));
            return services;
        }
    }
}
