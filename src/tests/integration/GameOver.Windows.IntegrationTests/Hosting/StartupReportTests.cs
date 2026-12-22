using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.Service.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.IntegrationTests.Hosting;

internal sealed class StartupReportTests
{
    [Test]
    public void Write_LogsCreation_WhenDataRootWasCreated()
    {
        // Act
        var records = Write(new StartupFacts(new RedirectionGuardEnabled(), new DataRootCreated()));

        // Assert
        records.ShouldBe([(LogLevel.Information, "Data root created.")]);
    }

    [Test]
    public void Write_LogsNothing_WhenDataRootWasVerified()
    {
        // Act
        var records = Write(new StartupFacts(new RedirectionGuardEnabled(), new DataRootVerified()));

        // Assert
        records.ShouldBeEmpty();
    }

    [Test]
    public void Write_LogsWarning_WhenRedirectionGuardIsUnavailable()
    {
        // Act
        var records = Write(new StartupFacts(new RedirectionGuardUnavailable(87), new DataRootVerified()));

        // Assert
        records.ShouldBe([(LogLevel.Warning, "RedirectionGuard unavailable: error 87.")]);
    }

    private static List<(LogLevel Level, string Message)> Write(StartupFacts facts)
    {
        var logger = new FakeLogger();
        StartupReport.Write(logger, facts);
        return [.. logger.Collector.GetSnapshot().Select(record => (record.Level, record.Message))];
    }
}
