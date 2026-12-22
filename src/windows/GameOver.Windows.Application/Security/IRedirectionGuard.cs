namespace GameOver.Windows.Application.Security;

public sealed record RedirectionGuardEnabled;

public sealed record RedirectionGuardUnavailable(int Win32Error);

public union RedirectionGuardResult(RedirectionGuardEnabled, RedirectionGuardUnavailable);

public interface IRedirectionGuard
{
    /// <summary>
    /// Stops this process from following junctions made by non-administrators, for the rest of its life.
    /// </summary>
    RedirectionGuardResult Enable();
}
