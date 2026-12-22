using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Security;

namespace GameOver.Windows.Service.Hosting;

internal sealed record StartupFacts(RedirectionGuardResult RedirectionGuard, EnsureDataRootResult DataRoot);

// The facts exist before the logger does, so they are written once after the host is built.
internal static class StartupReport
{
    public static void Write(ILogger logger, StartupFacts facts)
    {
        if (facts.RedirectionGuard is RedirectionGuardUnavailable unavailable)
            logger.LogWarning("RedirectionGuard unavailable: error {Win32Error}.", unavailable.Win32Error);

        if (facts.DataRoot is DataRootCreated)
            logger.LogInformation("Data root created.");
    }
}
