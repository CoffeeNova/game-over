using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Service.Bootstrap;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.IntegrationTests.Hosting;

[NonParallelizable]
public class SessionOptionsHostTests
{
    private ServiceHostFolders _folders = null!;

    [SetUp]
    public void SetUp() => _folders = new ServiceHostFolders();

    [TearDown]
    public void TearDown() => _folders.Dispose();

    [Test]
    public void CreateBuilder_SetsThirtySecondRefresh_WhenRunModeIsService()
    {
        // Act
        var interval = RefreshInterval([]);

        // Assert
        interval.ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Test]
    public void CreateBuilder_SetsFiveSecondRefresh_WhenRunModeIsConsole()
    {
        // Act
        var interval = RefreshInterval(["--console"]);

        // Assert
        interval.ShouldBe(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task CreateBuilder_UsesConfiguredRefresh_WhenRunModeIsConsole()
    {
        // Arrange
        await _folders.WriteMachineSettings(Sessions("00:00:12"), Token);

        // Act
        var interval = RefreshInterval(["--console"]);

        // Assert
        interval.ShouldBe(TimeSpan.FromSeconds(12));
    }

    [Test]
    public async Task CreateBuilder_UsesConfiguredRefresh_WhenRunModeIsService()
    {
        // Arrange
        await _folders.WriteMachineSettings(Sessions("00:00:12"), Token);

        // Act
        var interval = RefreshInterval([]);

        // Assert
        interval.ShouldBe(TimeSpan.FromSeconds(12));
    }

    [Test]
    public async Task StartAsync_Throws_WhenRefreshIntervalIsOutOfRange()
    {
        // Arrange
        await _folders.WriteMachineSettings(Sessions("00:10:00"), Token);
        using var host = ServiceHostFactory.CreateBuilder([], _folders.Paths).Build();

        // Act
        var exception = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(Token));

        // Assert
        exception.Message.ShouldContain("Sessions:RefreshInterval");
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static string Sessions(string interval) => $$"""{ "Sessions": { "RefreshInterval": "{{interval}}" } }""";

    private TimeSpan RefreshInterval(string[] args)
    {
        using var host = ServiceHostFactory.CreateBuilder(args, _folders.Paths).Build();
        return host.Services.GetRequiredService<IOptions<SessionOptions>>().Value.RefreshInterval;
    }
}
