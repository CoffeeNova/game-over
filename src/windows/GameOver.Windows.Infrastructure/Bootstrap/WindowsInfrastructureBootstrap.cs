using GameOver.Windows.Application.Agents;
using GameOver.Windows.Application.Credentials;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Application.Server;
using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Application.Time;
using GameOver.Windows.Domain.Accounting;
using GameOver.Windows.Domain.Credentials;
using GameOver.Windows.Domain.Time;
using GameOver.Windows.Infrastructure.Agents;
using GameOver.Windows.Infrastructure.Credentials;
using GameOver.Windows.Infrastructure.Data;
using GameOver.Windows.Infrastructure.Http;
using GameOver.Windows.Infrastructure.Server;
using GameOver.Windows.Infrastructure.Sessions;
using GameOver.Windows.Infrastructure.Time;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.Infrastructure.Bootstrap;

public static class WindowsInfrastructureBootstrap
{
    private static readonly TimeSpan _apiTimeout = TimeSpan.FromSeconds(30);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddWindowsInfrastructure(string dataRoot)
        {
            services.TryAddSingleton(TimeProvider.System);

            // First hosted service: the schema is ready before any other service starts.
            services.AddDbContext<LocalDbContext>(options =>
                LocalDbContext.Configure(options, Path.Combine(dataRoot, LocalDbContext.FileName))
            );
            services.AddHostedService<LocalDatabaseMigration>();
            services.AddSingleton<IWindowsSessions, WindowsSessions>();
            services.AddSingleton<IUnbiasedClock, WindowsUnbiasedClock>();
            services.AddSingleton<IUptimeClock, WindowsUptimeClock>();
            services.AddSingleton<IAgentProcesses, WindowsAgentProcesses>();
            services.AddSingleton<IRunningProcesses, WindowsRunningProcesses>();
            services.AddSingleton<IExecutablePaths, WindowsExecutablePaths>();
            services.AddSingleton<IUserDataProtection, DpapiUserDataProtection>();
            services.AddSingleton<IThreadIdentity, WindowsThreadIdentity>();
            services.AddSingleton<ILocalDatabaseGuard, LocalDatabaseGuard>();
            services.AddScoped<IUnitOfWork, UnitOfWork<LocalDbContext>>();
            services.AddScoped<
                IRepository<StoredDeviceCredential>,
                EfRepository<StoredDeviceCredential, LocalDbContext>
            >();
            services.AddScoped<IRepository<ControlledAccount>, EfRepository<ControlledAccount, LocalDbContext>>();
            services.AddScoped<IRepository<UsageInterval>, EfRepository<UsageInterval, LocalDbContext>>();
            services.AddScoped<IRepository<ClockState>, EfRepository<ClockState, LocalDbContext>>();
            services
                .AddApiClient(ServerHttpClient.Name)
                .ConfigureHttpClient(
                    (provider, client) =>
                        client.BaseAddress = new Uri(
                            provider.GetRequiredService<IOptions<ServerOptions>>().Value.BaseUrl!,
                            UriKind.Absolute
                        )
                );
            services.AddSingleton<IServerReachability, ServerReachability>();
            return services;
        }

        internal IHttpClientBuilder AddApiClient(string name)
        {
            services.TryAddSingleton<ApiHttpLogger>();
            services.AddKeyedSingleton<IApiClient>(name, (provider, _) =>
                new ApiClient(provider.GetRequiredService<IHttpClientFactory>(), name)
            );
            return services
                .AddHttpClient(name, client => client.Timeout = _apiTimeout)
                .RemoveAllLoggers()
                .AddLogger<ApiHttpLogger>(wrapHandlersPipeline: false);
        }
    }
}
