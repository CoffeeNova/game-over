using System.Net.Http.Headers;
using GameOver.Host.IntegrationTests.Identity.Parents;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Infrastructure.Parents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NSubstitute.Core;

namespace GameOver.Host.IntegrationTests.ErrorHandling;

// Replaces the Identity parent lock, so that a signed-in POST /api/v1/parents runs the given behavior where it takes
// the lock. The request still passes through authentication, the real endpoint, mediator, and pipeline behaviors.
internal sealed class ThrowingParentHost : IAsyncDisposable
{
    public const string Parents = "/api/v1/parents";

    private readonly TestIssuer _issuer;

    private ThrowingParentHost(TestIssuer issuer, GameOverFactory factory)
    {
        _issuer = issuer;
        Factory = factory;
        Client = factory.CreateClient();
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            issuer.Issue(Guid.NewGuid().ToString())
        );
    }

    public GameOverFactory Factory { get; }

    public HttpClient Client { get; }

    // The host filters the hosting request lines out (they print query strings). A test that must see when a request
    // has finished asks for them back; such a request must not carry anything sensitive.
    public static async Task<ThrowingParentHost> Create(
        string environmentName,
        Func<CallInfo, Task> acquire,
        bool logRequestLines = false
    )
    {
        var database = await MigratedDatabase.Create();
        var issuer = new TestIssuer { EmailVerified = true };
        var parentLock = Substitute.For<IParentLock>();
        parentLock.Acquire(Arg.Any<ProviderAccount>(), Arg.Any<CancellationToken>()).Returns(acquire);
        var factory = new GameOverFactory(
            database.ConnectionString,
            services =>
            {
                services
                    .AddHttpClient(IdentityProviderHttpClient.Name)
                    .ConfigurePrimaryHttpMessageHandler(() => issuer.Handler);
                services.AddScoped(_ => parentLock);
                services.AddLogging(logging =>
                {
                    logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging();
                    if (logRequestLines)
                        logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Information);
                });
            },
            environmentName: environmentName
        );
        return new ThrowingParentHost(issuer, factory);
    }

    public IReadOnlyList<FakeLogRecord> Logs() => Factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        _issuer.Dispose();
    }
}
