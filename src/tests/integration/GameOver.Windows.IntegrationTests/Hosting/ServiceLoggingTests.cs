using System.Diagnostics;
using System.Text.Json;
using GameOver.Windows.Service.Bootstrap;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

namespace GameOver.Windows.IntegrationTests.Hosting;

[NonParallelizable]
public class ServiceLoggingTests
{
    private const string StartedTemplate = "GameOver service started in {RunMode} mode.";

    private ServiceHostFolders _folders = null!;

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    [SetUp]
    public void SetUp() => _folders = new ServiceHostFolders();

    [TearDown]
    public void TearDown() => _folders.Dispose();

    [Test]
    public void CreateBuilder_AddsConsoleLogger_WhenConsoleArgumentIsGiven()
    {
        // Arrange and Act
        var builder = ServiceHostFactory.CreateBuilder(["--console"], _folders.Paths);

        // Assert
        HasConsoleProvider(builder).ShouldBeTrue();
    }

    [Test]
    public void CreateBuilder_AddsNoConsoleLogger_WhenConsoleArgumentIsMissing()
    {
        // Arrange and Act
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Assert
        HasConsoleProvider(builder).ShouldBeFalse();
    }

    [Test]
    public async Task StartAsync_WritesJsonLinesLogFile_WhenHostStartsAndStops()
    {
        // Arrange and Act
        await RunHost();

        // Assert
        var lines = ReadLogLines();
        lines.ShouldAllBe(line => IsJson(line));
        lines.Select(line => JsonElement.Parse(line).GetProperty("@mt").GetString()).ShouldContain(StartedTemplate);
    }

    [Test]
    public async Task StartAsync_LogsNoUserOrMachineName_WhenHostStartsAndStops()
    {
        // Arrange and Act
        await RunHost();

        // Assert
        var text = string.Join(Environment.NewLine, ReadLogLines());
        text.ShouldNotContain(Environment.UserName);
        text.ShouldNotContain(Environment.MachineName);
    }

    [Test]
    public async Task StartAsync_WritesLogs_WhenEnvironmentVariableDisablesLogging()
    {
        // Arrange
        var previous = Environment.GetEnvironmentVariable("Logging__LogLevel__Default");
        Environment.SetEnvironmentVariable("Logging__LogLevel__Default", "None");

        try
        {
            // Act
            await RunHost();
        }
        finally
        {
            Environment.SetEnvironmentVariable("Logging__LogLevel__Default", previous);
        }

        // Assert
        string.Join(Environment.NewLine, ReadLogLines()).ShouldContain("GameOver service started");
    }

    [Test]
    public async Task StopAsync_CompletesWithinTimeout_WhenBackgroundServiceObservesCancellation()
    {
        // Arrange
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);
        builder.Services.AddHostedService<WaitingService>();
        using var host = builder.Build();
        await host.StartAsync(Token);

        // Act
        var stopwatch = Stopwatch.StartNew();
        await host.StopAsync(Token);

        // Assert
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }

    private static bool HasConsoleProvider(HostApplicationBuilder builder) =>
        builder.Services.Any(descriptor =>
            descriptor.ServiceType == typeof(ILoggerProvider)
            && descriptor.ImplementationType == typeof(ConsoleLoggerProvider)
        );

    private static bool IsJson(string line)
    {
        using var document = JsonDocument.Parse(line);
        return document.RootElement.ValueKind == JsonValueKind.Object;
    }

    // The host is disposed before the file is read, so that Serilog flushes and closes it.
    private async Task RunHost()
    {
        using var host = ServiceHostFactory.CreateBuilder([], _folders.Paths).Build();
        await host.StartAsync(Token);
        await host.StopAsync(Token);
    }

    private string[] ReadLogLines()
    {
        var file = Directory.GetFiles(_folders.LogsFolder, "service-*.log").ShouldHaveSingleItem();
        return [.. File.ReadAllLines(file).Where(line => line.Length > 0)];
    }

    private sealed class WaitingService : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Shutdown requested: nothing is lost.
            }
        }
    }
}
