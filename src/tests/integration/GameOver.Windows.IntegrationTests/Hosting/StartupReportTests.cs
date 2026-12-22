using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.Service.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.IntegrationTests.Hosting;

internal sealed class StartupReportTests
{
    private const string DeveloperModeText =
        "Developer Mode is enabled; symbolic links by standard users are outside the protection.";

    private static readonly RedirectionGuardResult _guarded = new RedirectionGuardEnabled();

    public static IEnumerable<TestCaseData> Cases()
    {
        yield return Case(Facts(new DataRootCreated()), (LogLevel.Information, "Data root created."));
        yield return Case(Facts(new DataRootRepaired()), (LogLevel.Information, "Data root repaired."));
        yield return Case(Facts(new DataRootUnchanged()), (LogLevel.Information, "Data root unchanged."));
        yield return Case(
            Facts(new DataRootRecreated(RecreateReason.ReparsePoint)),
            (LogLevel.Warning, "Data root recreated (reparse point).")
        );
        yield return Case(
            Facts(new DataRootRecreated(RecreateReason.NotDirectory)),
            (LogLevel.Warning, "Data root recreated (not a directory).")
        );
        yield return Case(
            Facts(new DataRootRecreated(RecreateReason.ForeignOwner)),
            (LogLevel.Warning, "Data root recreated (foreign owner).")
        );
        yield return Case(
            Facts(new DataRootForeignEntriesRemoved()),
            (LogLevel.Warning, "Data root repaired (foreign entries removed).")
        );
        yield return Case(
            Facts(new DataRootUnchanged(), asideCleanupFailed: true),
            (LogLevel.Information, "Data root unchanged."),
            (LogLevel.Warning, "Removed data root copy could not be deleted; retrying at next start.")
        );
        yield return Case(
            Facts(new DataRootUnchanged(), new RedirectionGuardUnavailable(87)),
            (LogLevel.Warning, "RedirectionGuard unavailable: error 87."),
            (LogLevel.Information, "Data root unchanged.")
        );
        yield return Case(
            Facts(new DataRootUnchanged(), developerMode: true),
            (LogLevel.Information, "Data root unchanged."),
            (LogLevel.Warning, DeveloperModeText)
        );
    }

    [TestCaseSource(nameof(Cases))]
    public void Write_LogsExpectedRecords_WhenFactsAreGiven(
        StartupFacts facts,
        (LogLevel Level, string Message)[] expected
    )
    {
        // Arrange
        var logger = new FakeLogger();

        // Act
        StartupReport.Write(logger, facts);

        // Assert
        var records = logger.Collector.GetSnapshot().Select(record => (record.Level, record.Message)).ToList();
        records.ShouldBe(expected, ignoreOrder: true);
        records.ShouldAllBe(record => !record.Message.Contains("S-1-"));
    }

    private static TestCaseData Case(StartupFacts facts, params (LogLevel, string)[] expected) =>
        new TestCaseData(facts, expected).SetArgDisplayNames(expected[0].Item2);

    private static StartupFacts Facts(
        DataRootOutcome outcome,
        RedirectionGuardResult? guard = null,
        bool asideCleanupFailed = false,
        bool developerMode = false
    ) => new(guard ?? _guarded, new DataRootProtectionResult(outcome, asideCleanupFailed), developerMode);
}
