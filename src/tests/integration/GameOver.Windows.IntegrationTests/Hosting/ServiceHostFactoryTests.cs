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
    public void CreateBuilder_UsesAppSettings_WhenMachineFileIsMissing()
    {
        // Arrange
        _folders.WriteAppSettings(Setting("app"));

        // Act
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Assert
        builder.Configuration[Key].ShouldBe("app");
    }

    [Test]
    public void CreateBuilder_PrefersMachineFile_WhenBothFilesSetSameKey()
    {
        // Arrange
        _folders.WriteAppSettings(Setting("app"));
        _folders.WriteMachineSettings(Setting("machine"));

        // Act
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Assert
        builder.Configuration[Key].ShouldBe("machine");
    }

    [Test]
    public void CreateBuilder_PrefersCommandLine_WhenMachineFileSetsSameKey()
    {
        // Arrange
        _folders.WriteMachineSettings(Setting("machine"));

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
        ServiceHostFactory.RunModeOf(args).ShouldBe(ServiceRunMode.Console);
        ServiceHostFactory.RunModeOf([]).ShouldBe(ServiceRunMode.Service);
    }

    [Test]
    public void CreateBuilder_IgnoresEnvironmentVariables_WhenVariableSetsSameKey()
    {
        // Arrange
        _folders.WriteAppSettings(Setting("app"));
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
        // Arrange and Act
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Assert
        builder.Environment.EnvironmentName.ShouldBe("Production");
    }

    [Test]
    public void CreateBuilder_PrefersEnvironmentFile_WhenEnvironmentArgumentIsGiven()
    {
        // Arrange
        _folders.WriteAppSettings(Setting("app"));
        _folders.WriteEnvironmentSettings("Development", Setting("dev"));
        string[] args = ["--environment", "Development"];

        // Act
        var withoutMachine = ServiceHostFactory.CreateBuilder(args, _folders.Paths).Configuration[Key];
        _folders.WriteMachineSettings(Setting("machine"));
        var withMachine = ServiceHostFactory.CreateBuilder(args, _folders.Paths).Configuration[Key];

        // Assert
        withoutMachine.ShouldBe("dev");
        withMachine.ShouldBe("machine");
    }

    [Test]
    public void CreateBuilder_Throws_WhenMachineFileIsInvalidJson()
    {
        // Arrange
        _folders.WriteMachineSettings("{");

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

    private static string Setting(string value) => $$"""{ "Test": { "Value": "{{value}}" } }""";

    private sealed class ProcessVariable : IDisposable
    {
        private readonly string _name;
        private readonly string? _previous;

        public ProcessVariable(string name, string value)
        {
            _name = name;
            _previous = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        public void Dispose() => Environment.SetEnvironmentVariable(_name, _previous);
    }
}
