using System.Diagnostics;
using System.Text;

namespace GameOver.QualityTests.Inspection;

internal static class ToolProcess
{
    private const int OutputTailLines = 40;

    public static async Task<ToolResult> Run(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken
    )
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start {fileName}.");
        var output = new StringBuilder();
        var standardOutput = Pump(process.StandardOutput, output);
        var standardError = Pump(process.StandardError, output);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        await Task.WhenAll(standardOutput, standardError);
        return new ToolResult(process.ExitCode, Tail(output.ToString()));
    }

    private static async Task Pump(StreamReader reader, StringBuilder output)
    {
        while (await reader.ReadLineAsync() is { } line)
        {
            lock (output)
                output.AppendLine(line);
        }
    }

    private static string Tail(string text) =>
        string.Join(Environment.NewLine, text.Split(Environment.NewLine).TakeLast(OutputTailLines));
}

internal sealed record ToolResult(int ExitCode, string OutputTail);
