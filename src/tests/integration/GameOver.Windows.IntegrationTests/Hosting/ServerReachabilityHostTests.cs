using System.Diagnostics;
using System.Net;
using GameOver.Windows.Infrastructure.Server;
using GameOver.Windows.IntegrationTests.Server;
using GameOver.Windows.Service.Bootstrap;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.IntegrationTests.Hosting;

[NonParallelizable]
public class ServerReachabilityHostTests
{
    private ServiceHostFolders _folders = null!;

    private const string CheckCategory = "GameOver.Windows.Service.Hosting.ServerReachabilityCheck";

    [SetUp]
    public void SetUp() => _folders = new ServiceHostFolders();

    [TearDown]
    public void TearDown() => _folders.Dispose();

    [Test]
    public async Task StartAsync_Throws_WhenServerAddressIsMissing()
    {
        // Arrange
        await _folders.WriteAppSettings("{}", Token);
        using var host = Build([], out _);

        // Act
        var exception = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(Token));

        // Assert
        exception.Message.ShouldContain("Server:BaseUrl");
    }

    [Test]
    public async Task StartAsync_Throws_WhenHttpAddressIsUsedInProduction()
    {
        // Arrange
        await _folders.WriteAppSettings(Server("http://localhost:5080"), Token);
        using var host = Build([], out _);

        // Act
        var exception = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(Token));

        // Assert
        exception.Message.ShouldContain("Server:BaseUrl");
    }

    [Test]
    public async Task StartAsync_LogsServerReachable_WhenHttpAddressIsUsedInDevelopment()
    {
        // Arrange
        await _folders.WriteAppSettings(Server("http://localhost:5080"), Token);
        var stub = new StubServerHandler().RespondWith(HttpStatusCode.OK);
        using var host = Build(["--environment", "Development"], out var collector, stub);

        // Act
        await host.StartAsync(Token);
        var record = await WaitForCheckRecord(collector, Token);
        await host.StopAsync(Token);

        // Assert
        record.Level.ShouldBe(LogLevel.Information);
        stub.Requests.ShouldHaveSingleItem().ShouldBe(new Uri("http://localhost:5080/health/live"));
    }

    [Test]
    public async Task StartAsync_LogsServerUnreachableAndKeepsRunning_WhenPortIsClosed()
    {
        // Arrange
        using var host = Build([], out var collector);

        // Act
        await host.StartAsync(Token);
        var record = await WaitForCheckRecord(collector, Token);

        // Assert
        record.Level.ShouldBe(LogLevel.Warning);
        record.Message.ShouldContain("ConnectionFailed");
        host.Services.GetRequiredService<IHostApplicationLifetime>()
            .ApplicationStopping.IsCancellationRequested.ShouldBeFalse();
        await host.StopAsync(Token);
    }

    [Test]
    public async Task StartAsync_LogsNoUserOrMachineName_WhenCheckHasLogged()
    {
        // Arrange
        using var host = Build([], out var collector);

        // Act
        await host.StartAsync(Token);
        await WaitForCheckRecord(collector, Token);
        await host.StopAsync(Token);

        // Assert
        var text = string.Join(Environment.NewLine, collector.GetSnapshot().Select(record => record.Message));
        text.ShouldNotContain(Environment.UserName);
        text.ShouldNotContain(Environment.MachineName);
    }

    [Test]
    public async Task StopAsync_FinishesWithinShutdownTimeout_WhenCheckHangs()
    {
        // Arrange
        var stub = new StubServerHandler().Hang();
        using var host = Build([], out var collector, stub);
        await host.StartAsync(Token);

        // Act
        var stopwatch = Stopwatch.StartNew();
        await host.StopAsync(Token);

        // Assert
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
        stub.Requests.ShouldHaveSingleItem();
        collector
            .GetSnapshot()
            .Where(record => record.Category == CheckCategory)
            .ShouldAllBe(record => record.Level < LogLevel.Warning);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static string Server(string baseUrl) => $$"""{ "Server": { "BaseUrl": "{{baseUrl}}" } }""";

    private IHost Build(string[] args, out FakeLogCollector collector, StubServerHandler? stub = null)
    {
        var builder = ServiceHostFactory.CreateBuilder(args, _folders.Paths);
        builder.Logging.AddFakeLogging();
        if (stub is not null)
            builder.Services.AddHttpClient(ServerHttpClient.Name).ConfigurePrimaryHttpMessageHandler(() => stub);

        var host = builder.Build();
        collector = host.Services.GetFakeLogCollector();
        return host;
    }

    private static async Task<FakeLogRecord> WaitForCheckRecord(
        FakeLogCollector collector,
        CancellationToken cancellationToken
    )
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var record = collector.GetSnapshot().FirstOrDefault(record => record.Category == CheckCategory);
            if (record is not null)
                return record;

            await Task.Delay(25, cancellationToken);
        }

        throw new TimeoutException("The server check did not log within 5 seconds.");
    }
}
