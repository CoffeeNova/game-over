using System.Net.Http.Headers;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Infrastructure.Parents;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

internal sealed class ParentTokenTestHost : IAsyncDisposable
{
    private ParentTokenTestHost(MigratedDatabase database, TestIssuer issuer, GameOverFactory factory)
    {
        Database = database;
        Issuer = issuer;
        Factory = factory;
        Client = factory.CreateClient();
    }

    public MigratedDatabase Database { get; }

    public TestIssuer Issuer { get; }

    public GameOverFactory Factory { get; }

    public HttpClient Client { get; }

    public static async Task<ParentTokenTestHost> Create(TimeSpan? clockSkew = null)
    {
        var database = await MigratedDatabase.Create();
        var issuer = new TestIssuer();
        var factory = new GameOverFactory(database.ConnectionString, services =>
        {
            services
                .AddHttpClient(IdentityProviderHttpClient.Name)
                .ConfigurePrimaryHttpMessageHandler(() => issuer.Handler);
            services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging());
            services.AddAuthorization();
            if (clockSkew is { } skew)
            {
                services.PostConfigure<JwtBearerOptions>("Parent", options =>
                    options.TokenValidationParameters.ClockSkew = skew
                );
            }
            services.AddTransient<IStartupFilter, ParentProbeFilter>();
        });
        return new ParentTokenTestHost(database, issuer, factory);
    }

    public void UseToken(string token) =>
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    public IReadOnlyList<string> LogTexts() =>
        [.. Factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot().SelectMany(LogCapture.Texts)];

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        Issuer.Dispose();
    }

    private sealed class ParentProbeFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                next(app);
                app.UseRouting();
                app.UseAuthorization();
                app.UseEndpoints(endpoints =>
                    endpoints.MapGet("/test/parent-only", () => TypedResults.Ok()).RequireAuthorization("Parent")
                );
            };
    }
}

internal sealed record ParentTestResponse(Guid ParentId, bool EmailVerified);
