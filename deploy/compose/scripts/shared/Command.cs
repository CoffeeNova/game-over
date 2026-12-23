using System.Diagnostics;

internal sealed record CommandResult(int ExitCode, string Output, string Error);

internal static class Command
{
    // The arguments may carry secrets, so a failure reports the program and its error output only.
    public static async Task<string> Run(
        string fileName,
        IEnumerable<string> arguments,
        CancellationToken cancellationToken
    )
    {
        var result = await Capture(new ProcessStartInfo(fileName, arguments), cancellationToken);
        return result.ExitCode == 0
            ? result.Output
            : throw new InvalidOperationException($"{fileName} exited with {result.ExitCode}: {result.Error}");
    }

    public static async Task<CommandResult> Capture(ProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        using var process = Start(startInfo);
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await WaitOrKill(process, cancellationToken);
        return new CommandResult(process.ExitCode, await output, await error);
    }

    // The program writes to the console of the script.
    public static async Task<int> Attach(ProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        using var process = Start(startInfo);
        await WaitOrKill(process, cancellationToken);
        return process.ExitCode;
    }

    private static Process Start(ProcessStartInfo startInfo) =>
        Process.Start(startInfo) ?? throw new InvalidOperationException($"{startInfo.FileName} did not start.");

    private static async Task WaitOrKill(Process process, CancellationToken cancellationToken)
    {
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }
    }
}
