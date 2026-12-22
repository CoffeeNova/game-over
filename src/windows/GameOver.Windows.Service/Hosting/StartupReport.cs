using System.Diagnostics;
using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Security;

namespace GameOver.Windows.Service.Hosting;

internal sealed record StartupFacts(
    RedirectionGuardResult RedirectionGuard,
    DataRootProtectionResult DataRoot,
    bool DeveloperModeEnabled
);

// The facts exist before the logger does, so they are written once after the host is built.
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
            DataRootCreated or DataRootRepaired or DataRootUnchanged => () =>
                logger.LogInformation("Data root {Outcome}.", outcome.Describe()),
            DataRootRecreated or DataRootForeignEntriesRemoved => () =>
                logger.LogWarning("Data root {Outcome}.", outcome.Describe()),
            null => throw new UnreachableException(),
        };
}
