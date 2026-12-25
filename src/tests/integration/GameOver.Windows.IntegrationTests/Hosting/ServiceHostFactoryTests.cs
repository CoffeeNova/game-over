using GameOver.Windows.Application.Credentials;
using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Service.Bootstrap;
using GameOver.Windows.Service.Hosting;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.IntegrationTests.Hosting;

[NonParallelizable]
public class ServiceHostFactoryTests
{
    private const string Key = "Test:Value";

    private ServiceHostFolders _folders = null!;

    [SetUp]
    public void SetUp() => _folders = new ServiceHostFolders();

    [TearDown]
    public void TearDown() => _folders.Dispose();

    [Test]
    public void CreateBuilder_BuildsHostThatResolvesMediator_WhenPathsAreTemporary()
    {
        // Arrange
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Act
        using var host = builder.Build();
        using var scope = host.Services.CreateScope();

        // Assert
        scope.ServiceProvider.GetRequiredService<IMediator>().ShouldNotBeNull();
    }

    [Test]
    public void CreateBuilder_BuildsHostThatResolvesDeviceCredentials_WhenScopeIsCreated()
    {
        // Arrange
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Act
        using var host = builder.Build();
        using var scope = host.Services.CreateScope();

        // Assert
        scope.ServiceProvider.GetRequiredService<IDeviceCredentials>().ShouldNotBeNull();
    }

    [Test]
    public void CreateBuilder_BuildsHostThatResolvesSessionTracker_WhenPathsAreTemporary()
    {
        // Arrange
        using var host = ServiceHostFactory.CreateBuilder([], _folders.Paths).Build();

        // Act
        var tracker = host.Services.GetRequiredService<ISessionTracker>();

        // Assert
        tracker.ShouldBeSameAs(host.Services.GetRequiredService<ISessionTracker>());
    }

    [Test]
    public void CreateBuilder_StartsUsageMonitorAfterSessionMonitor_WhenHostIsBuilt()
    {
        // Arrange
        using var host = ServiceHostFactory.CreateBuilder([], _folders.Paths).Build();

        // Act
        var services = HostedServiceNames(host);

        // Assert
        string[] expected = ["LocalDatabaseMigration", "SessionMonitor", "UsageMonitor", "ServerReachabilityCheck"];
        services.Where(expected.Contains).ShouldBe(expected);
    }

    [Test]
    public void CreateBuilder_StartsAgentSupervisionAfterSessionMonitor_WhenRunModeIsService()
    {
        // Arrange
        using var host = ServiceHostFactory.CreateBuilder([], _folders.Paths).Build();

        // Act
        var services = HostedServiceNames(host);

        // Assert
        string[] expected = ["SessionMonitor", "AgentSupervision"];
        services.Where(expected.Contains).ShouldBe(expected);
    }

    [Test]
    public void CreateBuilder_HasNoAgentSupervision_WhenRunModeIsConsole()
    {
        // Arrange
        using var host = ServiceHostFactory.CreateBuilder(["--console"], _folders.Paths).Build();

        // Act
        var services = HostedServiceNames(host);

        // Assert
        services.ShouldContain("SessionMonitor");
        services.ShouldNotContain("AgentSupervision");
    }

    [Test]
    public void CreateBuilder_BuildsHostThatRejectsScopedService_WhenResolvedFromRoot()
    {
        // Arrange
        using var host = ServiceHostFactory.CreateBuilder([], _folders.Paths).Build();

        // Act and assert
        Should.Throw<InvalidOperationException>(() => host.Services.GetRequiredService<IDeviceCredentials>());
    }

    [Test]
    public async Task CreateBuilder_UsesAppSettings_WhenMachineFileIsMissing()
    {
        // Arrange
        await _folders.WriteAppSettings(Setting("app"), Token);

        // Act
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Assert
        builder.Configuration[Key].ShouldBe("app");
    }

    [Test]
    public async Task CreateBuilder_PrefersMachineFile_WhenBothFilesSetSameKey()
    {
        // Arrange
        await _folders.WriteAppSettings(Setting("app"), Token);
        await _folders.WriteMachineSettings(Setting("machine"), Token);

        // Act
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Assert
        builder.Configuration[Key].ShouldBe("machine");
    }

    [Test]
    public async Task CreateBuilder_PrefersCommandLine_WhenMachineFileSetsSameKey()
    {
        // Arrange
        await _folders.WriteMachineSettings(Setting("machine"), Token);

        // Act
        var builder = ServiceHostFactory.CreateBuilder(["--Test:Value=cli"], _folders.Paths);

        // Assert
        builder.Configuration[Key].ShouldBe("cli");
    }

    [Test]
    public void CreateBuilder_RemovesConsoleArgumentFromConfiguration_WhenConsoleArgumentIsGiven()
    {
        // Arrange
        string[] args = ["--console", "--Test:Value=cli", "--console"];

        // Act
        var builder = ServiceHostFactory.CreateBuilder(args, _folders.Paths);

        // Assert
        builder.Configuration[Key].ShouldBe("cli");
        builder.Configuration["console"].ShouldBeNull();
    }

    [Test]
    public void RunModeOf_ReturnsConsole_WhenConsoleArgumentIsGiven()
    {
        // Act
        var mode = ServiceHostFactory.RunModeOf(["--console", "--Test:Value=cli", "--console"]);

        // Assert
        mode.ShouldBe(ServiceRunMode.Console);
    }

    [Test]
    public void RunModeOf_ReturnsService_WhenConsoleArgumentIsMissing()
    {
        // Act
        var mode = ServiceHostFactory.RunModeOf([]);

        // Assert
        mode.ShouldBe(ServiceRunMode.Service);
    }

    [Test]
    public async Task CreateBuilder_IgnoresEnvironmentVariables_WhenVariableSetsSameKey()
    {
        // Arrange
        await _folders.WriteAppSettings(Setting("app"), Token);
        using var variable = new ProcessVariable("Test__Value", "env");

        // Act
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Assert
        builder.Configuration[Key].ShouldBe("app");
    }

    [Test]
    public void CreateBuilder_IgnoresDotnetHostVariables_WhenEnvironmentAndContentRootAreSet()
    {
        // Arrange
        using var environment = new ProcessVariable("DOTNET_ENVIRONMENT", "Development");
        using var contentRoot = new ProcessVariable("DOTNET_CONTENTROOT", Path.GetTempPath());

        // Act
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Assert
        builder.Environment.EnvironmentName.ShouldBe("Production");
        Path.TrimEndingDirectorySeparator(builder.Environment.ContentRootPath)
            .ShouldBe(Path.TrimEndingDirectorySeparator(_folders.Paths.ContentRoot));
    }

    [Test]
    public void CreateBuilder_UsesEnvironmentFromCommandLine_WhenEnvironmentArgumentIsGiven()
    {
        // Arrange
        string[] args = ["--environment", "Development"];

        // Act
        var builder = ServiceHostFactory.CreateBuilder(args, _folders.Paths);

        // Assert
        builder.Environment.EnvironmentName.ShouldBe("Development");
    }

    [Test]
    public void CreateBuilder_UsesProductionEnvironment_WhenNoEnvironmentArgumentIsGiven()
    {
        // Act
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Assert
        builder.Environment.EnvironmentName.ShouldBe("Production");
    }

    [Test]
    public async Task CreateBuilder_PrefersEnvironmentFile_WhenEnvironmentArgumentIsGiven()
    {
        // Arrange
        await _folders.WriteAppSettings(Setting("app"), Token);
        await _folders.WriteEnvironmentSettings("Development", Setting("dev"), Token);
        string[] args = ["--environment", "Development"];

        // Act
        var withoutMachine = ServiceHostFactory.CreateBuilder(args, _folders.Paths).Configuration[Key];
        await _folders.WriteMachineSettings(Setting("machine"), Token);
        var withMachine = ServiceHostFactory.CreateBuilder(args, _folders.Paths).Configuration[Key];

        // Assert
        withoutMachine.ShouldBe("dev");
        withMachine.ShouldBe("machine");
    }

    [Test]
    public async Task CreateBuilder_Throws_WhenMachineFileIsInvalidJson()
    {
        // Arrange
        await _folders.WriteMachineSettings("{", Token);

        // Act
        var exception = Should.Throw<InvalidDataException>(() => ServiceHostFactory.CreateBuilder([], _folders.Paths));

        // Assert
        exception.Message.ShouldContain("appsettings.machine.json");
    }

    [Test]
    public void CreateBuilder_SetsShutdownTimeoutToTenSeconds_WhenHostIsBuilt()
    {
        // Arrange
        using var host = ServiceHostFactory.CreateBuilder([], _folders.Paths).Build();

        // Act
        var options = host.Services.GetRequiredService<IOptions<HostOptions>>().Value;

        // Assert
        options.ShutdownTimeout.ShouldBe(TimeSpan.FromSeconds(10));
    }

    [Test]
    public void CreateBuilder_SetsThirtySecondServerTimeout_WhenHostIsBuilt()
    {
        // Arrange
        using var host = ServiceHostFactory.CreateBuilder([], _folders.Paths).Build();

        // Act
        var client = host.Services.GetRequiredService<IHttpClientFactory>().CreateClient("server");

        // Assert
        client.Timeout.ShouldBe(TimeSpan.FromSeconds(30));
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static IReadOnlyList<string> HostedServiceNames(IHost host) =>
        [.. host.Services.GetServices<IHostedService>().Select(service => service.GetType().Name)];

    private static string Setting(string value) => $$"""{ "Test": { "Value": "{{value}}" } }""";
}
