using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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
        /// and the module's <see cref="IUnitOfWork"/> keyed by <paramref name="moduleKey"/>.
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
                        .AddInterceptors(serviceProvider.GetRequiredService<AuditInterceptor>())
            );
            services.AddKeyedScoped<IUnitOfWork, UnitOfWork<TContext>>(moduleKey);
            return services;
        }
    }
}
