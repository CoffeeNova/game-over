using System.Net;
using System.Threading.RateLimiting;
using GameOver.BuildingBlocks.Api.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.RateLimiting;

internal sealed class RateLimitTestHost : IAsyncDisposable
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

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
    }

    private static void Configure(IServiceCollection services)
    {
        services.AddFakeLogging();
        services.AddRateLimiter(options =>
            options.AddPolicy(Policy, context =>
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
        services.AddSingleton<IStartupFilter>(
            new ProbeStartupFilter(endpoints =>
                endpoints.MapGet(Path, () => TypedResults.Ok()).AllowAnonymous().RequireRateLimiting(Policy)
            )
        );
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
}
