using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.Service.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

[NonParallelizable]
public class ServiceStartupTests
{
    private ServiceHostFolders _folders = null!;

    [SetUp]
    public void SetUp() => _folders = new ServiceHostFolders();

    [TearDown]
    public void TearDown() => _folders.Dispose();

    [Test]
    public void CreateHost_ThrowsWithReason_WhenDataRootIsRejected()
    {
        // Arrange
        var protection = ProtectionReturning(new DataRootRejectedError(DataRootDefect.ForeignOwner));

        // Act
        var start = () => CreateHost(protection);

        // Assert
        start
            .ShouldThrow<InvalidOperationException>()
            .Message.ShouldBe($"Data root rejected (foreign owner): {_folders.Paths.DataRoot}.");
        File.Exists(Path.Combine(_folders.Paths.DataRoot, "service.lock")).ShouldBeFalse();
        Directory.Exists(_folders.LogsFolder).ShouldBeFalse();
    }

    [Test]
    public void CreateHost_EnsuresDataRootBeforeBuilding_WhenDataRootIsVerified()
    {
        // Arrange
        var protection = Substitute.For<IDataRootProtection>();
        protection
            .Ensure(Arg.Any<string>())
            .Returns(_ =>
            {
                Directory.Exists(_folders.LogsFolder).ShouldBeFalse();
                return new DataRootVerified();
            });

        // Act
        using var started = CreateHost(protection);

        // Assert
        protection.Received(1).Ensure(_folders.Paths.DataRoot);
    }

    [Test]
    public void CreateHost_Throws_WhenAnotherInstanceHoldsTheLock()
    {
        // Arrange
        var protection = ProtectionReturning(new DataRootVerified());
        using var first = CreateHost(protection);

        // Act
        var second = () => CreateHost(protection);

        // Assert
        second.ShouldThrow<InvalidOperationException>();
    }

    private SingleInstanceHost CreateHost(IDataRootProtection protection) =>
        ServiceStartup.CreateHost([], _folders.Paths, new RedirectionGuardEnabled(), protection);

    private static IDataRootProtection ProtectionReturning(EnsureDataRootResult result)
    {
        var protection = Substitute.For<IDataRootProtection>();
        protection.Ensure(Arg.Any<string>()).Returns(result);
        return protection;
    }
}
