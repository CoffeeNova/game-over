using System.Net.Http.Headers;
using GameOver.Host.IntegrationTests.Identity.Parents;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Host.IntegrationTests.Identity;

// A migrated database, a test issuer, fake logging, and probe endpoints. A host for one token kind adds its own
// services and probes through Build.
internal abstract class TokenTestHost : IAsyncDisposable
{
    public const string ParentOnly = "/test/parent-only";

    protected TokenTestHost(HostParts parts)
    {
        Database = parts.Database;
        Issuer = parts.Issuer;
        Factory = parts.Factory;
        Client = parts.Factory.CreateClient();
    }

    public MigratedDatabase Database { get; }

    public TestIssuer Issuer { get; }

    public GameOverFactory Factory { get; }

    public HttpClient Client { get; }

    public void UseToken(string token) =>
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    public void ClearLogs() => Factory.Services.GetRequiredService<FakeLogCollector>().Clear();

    public IReadOnlyList<FakeLogRecord> Logs() => Factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();

    public IReadOnlyList<string> LogTexts() => [.. Logs().SelectMany(LogCapture.Texts)];

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        Issuer.Dispose();
    }

    protected static void MapParentOnly(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(ParentOnly, () => TypedResults.Ok()).RequireAuthorization(ParentPolicies.ParentAccount);

    protected static async Task<HostParts> Build(
        Action<IServiceCollection> configure,
        Action<IEndpointRouteBuilder> mapProbes
    )
    {
        var database = await MigratedDatabase.Create();
        var issuer = new TestIssuer();
        var factory = new GameOverFactory(database.ConnectionString, services =>
        {
            services.UseIdentityProviderHandler(() => issuer.Handler);
            services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging());
            services.AddSingleton<IStartupFilter>(new ProbeStartupFilter(mapProbes));
            configure(services);
        });
        return new HostParts(database, issuer, factory);
    }

    protected sealed record HostParts(MigratedDatabase Database, TestIssuer Issuer, GameOverFactory Factory);
}
