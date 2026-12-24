using GameOver.Windows.Application.Security;
using GameOver.Windows.Application.Storage;
using GameOver.Windows.Service.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

[NonParallelizable]
public class ServiceStartupTests
{
    private ServiceHostFolders _folders = null!;
    private StartupFiles _startup = null!;

    [SetUp]
    public void SetUp()
    {
        _folders = new ServiceHostFolders();
        _startup = new StartupFiles(_folders.Paths);
    }

    [TearDown]
    public void TearDown() => _folders.Dispose();

    [Test]
    public void CreateHost_ThrowsWithReasonAndTakesNoLock_WhenDataRootIsRejected()
    {
        // Arrange
        _startup.UseSecurity(new FolderSecurity(OwnerIsTrusted: false, IsProtected: true));

        // Act
        var start = () => CreateHost();

        // Assert
        start
            .ShouldThrow<InvalidOperationException>()
            .Message.ShouldBe($"Data root rejected (foreign owner): {_folders.Paths.DataRoot}.");
        _startup.Files.DidNotReceiveWithAnyArgs().OpenExclusively(default!);
        Directory.Exists(_folders.LogsFolder).ShouldBeFalse();
    }

    [Test]
    public void CreateHost_ChecksDataRootThenLocksBeforeBuilding_WhenDataRootIsVerified()
    {
        // Arrange
        _startup
            .Files.OpenExclusively(_startup.LockFile)
            .Returns(_ =>
            {
                Directory.Exists(_folders.LogsFolder).ShouldBeFalse();
                return Substitute.For<IDisposable>();
            });

        // Act
        using var started = CreateHost();

        // Assert
        Received.InOrder(() =>
        {
            _startup.Files.GetFolderSecurity(_folders.Paths.DataRoot);
            _startup.Files.OpenExclusively(_startup.LockFile);
        });
    }

    [Test]
    public void CreateHost_Throws_WhenAnotherInstanceHoldsTheLock()
    {
        // Arrange
        _startup.Files.OpenExclusively(_startup.LockFile).Returns((IDisposable?)null);

        // Act
        var start = () => CreateHost();

        // Assert
        start
            .ShouldThrow<InvalidOperationException>()
            .Message.ShouldBe("Another GameOver service instance is running.");
        Directory.Exists(_folders.LogsFolder).ShouldBeFalse();
    }

    [Test]
    public void CreateHost_HoldsTheLockUntilHostIsDisposed_WhenDataRootIsVerified()
    {
        // Arrange
        var heldFile = Substitute.For<IDisposable>();
        _startup.Files.OpenExclusively(_startup.LockFile).Returns(heldFile);

        // Act
        var started = CreateHost();

        // Assert
        heldFile.DidNotReceive().Dispose();
        started.Dispose();
        heldFile.Received(1).Dispose();
    }

    [Test]
    public void CreateHost_UsesConnectionLifetime_WhenConnectionIsGiven()
    {
        // Arrange
        using var connection = new FakeServiceConnection();

        // Act
        using var started = CreateHost(connection);

        // Assert
        started.Host.Services.GetRequiredService<IHostLifetime>().ShouldBeOfType<ServiceConnectionLifetime>();
    }

    [Test]
    public void CreateHost_UsesNoConnectionLifetime_WhenConnectionIsMissing()
    {
        // Act
        using var started = CreateHost();

        // Assert
        started.Host.Services.GetRequiredService<IHostLifetime>().ShouldNotBeOfType<ServiceConnectionLifetime>();
    }

    private SingleInstanceHost CreateHost(IServiceConnection? connection = null) =>
        ServiceStartup.CreateHost([], _folders.Paths, new RedirectionGuardEnabled(), _startup.Files, connection);
}
