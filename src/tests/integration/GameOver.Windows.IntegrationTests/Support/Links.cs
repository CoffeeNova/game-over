using System.Diagnostics;

namespace GameOver.Windows.IntegrationTests.Support;

internal static class Links
{
    private static readonly TimeSpan _basicUserTimeout = TimeSpan.FromSeconds(20);

    public static async Task CreateAsAdministrator(string link, string target)
    {
        await Mklink($"/J \"{link}\" \"{target}\"");
        File.GetAttributes(link).HasFlag(FileAttributes.ReparsePoint).ShouldBeTrue();
    }

    public static async Task CreateHardLink(string link, string target)
    {
        await Mklink($"/H \"{link}\" \"{target}\"");
        File.Exists(link).ShouldBeTrue();
    }

    // runas starts the process and returns at once, so the test waits for the link to appear.
    public static async Task CreateAsBasicUser(string link, string target)
    {
        using var process = Process.Start(
            new ProcessStartInfo(
                "runas.exe",
                $"/trustlevel:0x20000 \"cmd /c mklink /J \\\"{link}\\\" \\\"{target}\\\"\""
            )
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            }
        )!;
        var deadline = DateTime.UtcNow + _basicUserTimeout;
        while (!Directory.Exists(link) && DateTime.UtcNow < deadline)
            await Task.Delay(100);

        Directory.Exists(link).ShouldBeTrue("The basic user junction was not created.");
    }

    private static async Task Mklink(string arguments)
    {
        using var process = Process.Start(
            new ProcessStartInfo("cmd.exe", $"/c mklink {arguments}")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
            }
        )!;
        await process.WaitForExitAsync();
    }
}
