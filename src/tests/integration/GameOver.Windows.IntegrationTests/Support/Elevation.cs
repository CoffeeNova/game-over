using System.Security.Principal;

namespace GameOver.Windows.IntegrationTests.Support;

// Tests that change owners or apply the protected ACL need an elevated process.
// Locally they are Inconclusive without it; on CI they fail, so a runner that lost elevation cannot skip them silently.
internal static class Elevation
{
    public static void Require()
    {
        if (IsElevated)
            return;

        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
            Assert.Fail("The test process is not elevated, but CI must run the Elevated tests.");

        Assume.That(IsElevated, "The test needs an elevated process.");
    }

    private static bool IsElevated =>
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
}
