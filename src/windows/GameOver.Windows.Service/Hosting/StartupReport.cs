using System.Diagnostics;
using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Security;

namespace GameOver.Windows.Service.Hosting;

internal sealed record StartupFacts(
    RedirectionGuardResult RedirectionGuard,
    DataRootProtectionResult DataRoot,
    bool DeveloperModeEnabled
);

// The facts exist before the logger does, so they are written once after the host is built. No SIDs, names, or counts.
internal static class StartupReport
{
    public static void Write(ILogger logger, StartupFacts facts)
    {
        ReportRedirectionGuard(logger, facts.RedirectionGuard)();
        ReportOutcome(logger, facts.DataRoot.Outcome)();
        if (facts.DataRoot.AsideCleanupFailed)
            ReportAsideCleanupFailed(logger);

        if (facts.DeveloperModeEnabled)
            ReportDeveloperMode(logger);
    }

    private static void ReportAsideCleanupFailed(ILogger logger) =>
        logger.LogWarning("Removed data root copy could not be deleted; retrying at next start.");

    private static void ReportDeveloperMode(ILogger logger) =>
        logger.LogWarning("Developer Mode is enabled; symbolic links by standard users are outside the protection.");

    private static Action ReportRedirectionGuard(ILogger logger, RedirectionGuardResult result) =>
        result switch
        {
            RedirectionGuardEnabled => () => { },
            RedirectionGuardUnavailable unavailable => () =>
                logger.LogWarning("RedirectionGuard unavailable: error {Win32Error}.", unavailable.Win32Error),
            null => throw new UnreachableException(),
        };

    private static Action ReportOutcome(ILogger logger, DataRootOutcome outcome) =>
        outcome switch
        {
            DataRootCreated => () => logger.LogInformation("Data root {Outcome}.", "created"),
            DataRootRepaired => () => logger.LogInformation("Data root {Outcome}.", "repaired"),
            DataRootUnchanged => () => logger.LogInformation("Data root {Outcome}.", "unchanged"),
            DataRootRecreated recreated => () =>
                logger.LogWarning("Data root recreated: {Reason}.", ReasonText(recreated.Reason)),
            DataRootForeignEntriesRemoved => () => logger.LogWarning("Data root repaired: foreign entries removed."),
        };

    private static string ReasonText(RecreateReason reason) =>
        reason switch
        {
            RecreateReason.ReparsePoint => "reparse point",
            RecreateReason.NotDirectory => "not a directory",
            RecreateReason.ForeignOwner => "foreign owner",
            _ => throw new ArgumentOutOfRangeException(nameof(reason)),
        };
}
