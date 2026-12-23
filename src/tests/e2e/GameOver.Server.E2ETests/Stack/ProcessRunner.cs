using System.Diagnostics;

namespace GameOver.Server.E2ETests.Stack;

internal static class ProcessRunner
{
    public static async Task<string> Run(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken
    )
    {
        using var process = Start(fileName, arguments, workingDirectory);
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var errorText = await error;
        return process.ExitCode == 0 ? await output : throw Failed(fileName, process.ExitCode, errorText.Length);
    }

    private static Process Start(string fileName, IReadOnlyList<string> arguments, string workingDirectory)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = workingDirectory,
        };
        return Process.Start(startInfo) ?? throw new InvalidOperationException($"{fileName} did not start.");
    }

    // Arguments can hold a secret, and a tool's error output can repeat them.
    private static InvalidOperationException Failed(string fileName, int exitCode, int errorLength) =>
        new($"{fileName} exited with {exitCode} and wrote {errorLength} characters of error output (not shown).");
}
