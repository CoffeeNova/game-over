using System.Net;
using System.Threading.RateLimiting;
using GameOver.Devices.Api.RateLimiting;
using GameOver.Families.Api.Bootstrap;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.RateLimiting;

internal sealed class RateLimitTestHost : IDisposable
{
    public const string Path = "/test/limited";
    public const string RemoteAddressHeader = "X-Test-Remote-Ip";
    private const string Policy = "test-network";

    public RateLimitTestHost(IReadOnlyDictionary<string, string?>? settings = null)
    {
        Factory = new GameOverFactory(PostgresFixture.ConnectionString, Configure, settings);
        Client = Factory.CreateClient();
    }

    public GameOverFactory Factory { get; }

    public HttpClient Client { get; }

    public void Dispose()
    {
        Client.Dispose();
        Factory.Dispose();
    }

    private static void Configure(IServiceCollection services)
    {
        services.AddFakeLogging();
        services.AddRateLimiter(options =>
            options.AddPolicy(
                Policy,
                context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        ClientNetwork.Of(context.Connection.RemoteIpAddress),
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 3,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        }
                    )
            )
        );
        services.AddSingleton<IStartupFilter, RemoteAddressStartupFilter>();
        services.AddSingleton<IStartupFilter, LimitedProbeStartupFilter>();
    }

    private sealed class RemoteAddressStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use(
                    async (context, nextMiddleware) =>
                    {
                        if (context.Request.Headers.TryGetValue(RemoteAddressHeader, out var address))
                            context.Connection.RemoteIpAddress = IPAddress.Parse(address.ToString());
                        await nextMiddleware(context);
                    }
                );
                next(app);
            };
    }

    private sealed class LimitedProbeStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                next(app);
                app.UseRouting();
                app.UseAuthorization();
                app.UseFamilyScope();
                app.UseRateLimiter();
                app.UseEndpoints(endpoints =>
                    endpoints.MapGet(Path, () => TypedResults.Ok()).AllowAnonymous().RequireRateLimiting(Policy)
                );
            };
    }
}
