using System.Text.Json;
using GameOver.Windows.Service.Bootstrap;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Logging.EventLog;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.IntegrationTests.Hosting;

[NonParallelizable]
public class ServiceLoggingTests
{
    private ServiceHostFolders _folders = null!;

    private const string StartedTemplate = "GameOver service started in {RunMode} mode.";

    [SetUp]
    public void SetUp() => _folders = new ServiceHostFolders();

    [TearDown]
    public void TearDown() => _folders.Dispose();

    [Test]
    public void CreateBuilder_AddsConsoleLogger_WhenConsoleArgumentIsGiven()
    {
        // Act
        var builder = ServiceHostFactory.CreateBuilder(["--console"], _folders.Paths);

        // Assert
        HasConsoleProvider(builder).ShouldBeTrue();
    }

    [Test]
    public void CreateBuilder_AddsNoConsoleLogger_WhenConsoleArgumentIsMissing()
    {
        // Act
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Assert
        HasConsoleProvider(builder).ShouldBeFalse();
    }

    [Test]
    public async Task CreateBuilder_FiltersEventLogToWarning_WhenHostIsBuilt()
    {
        // Arrange
        var host = ServiceHostFactory.CreateBuilder([], _folders.Paths).Build();
        try
        {
            // Act
            var options = host.Services.GetRequiredService<IOptions<LoggerFilterOptions>>().Value;

            // Assert
            var filter = options
                .Rules.Single(rule =>
                    rule.ProviderName == typeof(EventLogLoggerProvider).FullName && rule.Filter != null
                )
                .Filter!;
            filter(null, null, LogLevel.Information).ShouldBeFalse();
            filter(null, null, LogLevel.Warning).ShouldBeTrue();
        }
        finally
        {
            await DisposeHost(host);
        }
    }

    [Test]
    public async Task StartAsync_WritesJsonLinesLogFile_WhenHostStartsAndStops()
    {
        // Act
        await RunHost([], Token);

        // Assert
        var lines = await ReadLogLines(Token);
        lines.ShouldAllBe(line => IsJson(line));
        lines.Select(line => JsonElement.Parse(line).GetProperty("@mt").GetString()).ShouldContain(StartedTemplate);
    }

    [Test]
    public async Task StartAsync_LogsThatAgentsAreNotStarted_WhenRunModeIsConsole()
    {
        // Act
        await RunHost(["--console"], Token);

        // Assert
        var lines = await ReadLogLines(Token);
        lines
            .Select(line => JsonElement.Parse(line).GetProperty("@mt").GetString())
            .ShouldContain("Agents are not started in console mode.");
    }

    [Test]
    public async Task StartAsync_LogsNoUserOrMachineName_WhenHostStartsAndStops()
    {
        // Act
        await RunHost([], Token);

        // Assert
        // EF Core logs the database path, and the temporary data root of the test is inside the user's profile.
        var dataRoot = JsonSerializer.Serialize(_folders.Paths.DataRoot).Trim('"');
        var text = string.Join(Environment.NewLine, await ReadLogLines(Token))
            .Replace(dataRoot, string.Empty, StringComparison.OrdinalIgnoreCase);
        text.ShouldNotContain(Environment.UserName);
        text.ShouldNotContain(Environment.MachineName);
    }

    [Test]
    public async Task StartAsync_WritesLogs_WhenEnvironmentVariableDisablesLogging()
    {
        // Arrange
        using var variable = new ProcessVariable("Logging__LogLevel__Default", "None");

        // Act
        await RunHost([], Token);

        // Assert
        string.Join(Environment.NewLine, await ReadLogLines(Token)).ShouldContain("GameOver service started");
    }

    [Test]
    public async Task StartAsync_WritesOnlyConfiguredLevels_WhenLogLevelsAreSet()
    {
        // Arrange
        await _folders.WriteMachineSettings(
            """{ "Logging": { "LogLevel": { "Default": "Information", "Microsoft": "Warning" } } }""",
            Token
        );

        // Act
        await RunHost([], Token);

        // Assert
        var lines = await ReadLogLines(Token);
        var sources = lines.Select(line => JsonElement.Parse(line).GetProperty("SourceContext").GetString()!).ToList();
        sources.ShouldNotBeEmpty();
        sources.ShouldNotContain(source => source.StartsWith("Microsoft.", StringComparison.Ordinal));
        lines.ShouldNotContain(line => line.Contains("\"@l\":\"Debug\"", StringComparison.Ordinal));
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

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
    private async Task RunHost(string[] args, CancellationToken cancellationToken)
    {
        var host = ServiceHostFactory.CreateBuilder(args, _folders.Paths).Build();
        try
        {
            await host.StartAsync(cancellationToken);
            await host.StopAsync(cancellationToken);
        }
        finally
        {
            await DisposeHost(host);
        }
    }

    private static async Task DisposeHost(IHost host)
    {
        if (host is IAsyncDisposable disposable)
            await disposable.DisposeAsync();
    }

    private async Task<string[]> ReadLogLines(CancellationToken cancellationToken)
    {
        var file = Directory.GetFiles(_folders.LogsFolder, "service-*.log").ShouldHaveSingleItem();
        var lines = await File.ReadAllLinesAsync(file, cancellationToken);
        return [.. lines.Where(line => line.Length > 0)];
    }
}
