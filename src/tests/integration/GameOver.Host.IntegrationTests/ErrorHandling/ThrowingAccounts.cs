using GameOver.Identity.Application.Accounts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NSubstitute.Core;

namespace GameOver.Host.IntegrationTests.ErrorHandling;

// Replaces the Identity account port, so that a registration request runs the given behavior where it looks up
// the account. The request still passes through the real endpoint, mediator, and pipeline behaviors.
internal static class ThrowingAccounts
{
    public const string Registrations = "/api/v1/registrations";

    public static readonly object ValidBody = new { email = "parent@example.com", password = "Pr0be-secret-value" };

    // The host filters the hosting request lines out (they print query strings). A test that must see when a request
    // has finished asks for them back; such a request must not carry anything sensitive.
    public static GameOverFactory CreateFactory(
        string environmentName,
        Func<CallInfo, Task<ParentAccount?>> find,
        bool logRequestLines = false
    )
    {
        var accounts = Substitute.For<IParentAccounts>();
        accounts.Find(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(find);
        return new GameOverFactory(
            PostgresFixture.ConnectionString,
            services =>
            {
                services.AddScoped(_ => accounts);
                services.AddLogging(logging =>
                {
                    logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging();
                    if (logRequestLines)
                        logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Information);
                });
            },
            environmentName: environmentName
        );
    }

    public static IReadOnlyList<FakeLogRecord> Logs(GameOverFactory factory) =>
        factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();
}
