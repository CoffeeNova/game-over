using System.Diagnostics;

namespace GameOver.Host.IntegrationTests.Migrations;

internal sealed record HostProcessResult(int ExitCode, string Output);

/// <summary>
/// Runs the built API host (<c>GameOver.Host.dll</c> in the test output) as a separate process, the way a deploy job
/// runs the image.
/// </summary>
internal static class HostProcess
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(60);
    private const string ConnectionStringVariable = "Database__ConnectionString";
    private const string EnvironmentVariable = "ASPNETCORE_ENVIRONMENT";

    // Never inherit Development from the test runner: the host would read the developer's user secrets (ADR-0019).
    private const string HostEnvironment = "Testing";

    public static async Task<HostProcessResult> Run(
        string[] args,
        string? connectionString,
        CancellationToken cancellationToken
    )
    {
        var startInfo = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("exec");
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "GameOver.Host.dll"));
        foreach (var arg in args)
            startInfo.ArgumentList.Add(arg);
        startInfo.Environment[EnvironmentVariable] = HostEnvironment;
        // Startup validation covers every module's options, so the migrate command needs valid SMTP settings too.
        startInfo.Environment["Identity__EmailVerification__PublicBaseUrl"] = "http://localhost";
        startInfo.Environment["Notifications__Smtp__Host"] = "localhost";
        startInfo.Environment["Notifications__Smtp__SenderAddress"] = "no-reply@gameover.test";
        startInfo.Environment.Remove(ConnectionStringVariable);
        if (connectionString is not null)
            startInfo.Environment[ConnectionStringVariable] = connectionString;

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The host process did not start.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"The host process did not exit within {_timeout}.");
        }

        return new HostProcessResult(process.ExitCode, await output + await error);
    }
}
