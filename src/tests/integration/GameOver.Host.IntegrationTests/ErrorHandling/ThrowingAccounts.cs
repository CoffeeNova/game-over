using GameOver.Identity.Application.Accounts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NSubstitute.Core;

namespace GameOver.Host.IntegrationTests.ErrorHandling;

// Replaces the Identity account port, so that a registration request runs the given behavior where it checks whether
// the account exists. The request still passes through the real endpoint, mediator, and pipeline behaviors.
internal static class ThrowingAccounts
{
    public const string Registrations = "/api/v1/registrations";

    public static readonly object ValidBody = new { email = "parent@example.com", password = "Pr0be-secret-value" };

    public static GameOverFactory CreateFactory(string environmentName, Func<CallInfo, Task<bool>> exists)
    {
        var accounts = Substitute.For<IParentAccounts>();
        accounts.Exists(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(exists);
        return new GameOverFactory(
            PostgresFixture.ConnectionString,
            services =>
            {
                services.AddScoped(_ => accounts);
                services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging());
            },
            environmentName: environmentName
        );
    }

    public static IReadOnlyList<FakeLogRecord> Logs(GameOverFactory factory) =>
        factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();
}
