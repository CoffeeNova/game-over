using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.Service.Hosting;
using NSubstitute.ExceptionExtensions;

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
    public void CreateHost_Throws_WhenDataRootCannotBeProtected()
    {
        // Arrange
        var protection = Substitute.For<IDataRootProtection>();
        protection.Protect(Arg.Any<string>()).Throws(new InvalidOperationException("Data root could not be secured."));

        // Act
        var start = () => CreateHost(protection);

        // Assert
        start.ShouldThrow<InvalidOperationException>();
        Directory.Exists(_folders.LogsFolder).ShouldBeFalse();
    }

    [Test]
    public void CreateHost_ProtectsDataRootBeforeBuilding_WhenProtectionSucceeds()
    {
        // Arrange
        var result = new DataRootProtectionResult(new DataRootUnchanged(), false);
        var protection = Substitute.For<IDataRootProtection>();
        protection
            .Protect(Arg.Any<string>())
            .Returns(_ =>
            {
                Directory.Exists(_folders.LogsFolder).ShouldBeFalse();
                return result;
            });

        // Act
        using var started = CreateHost(protection);

        // Assert
        protection.Received(1).Protect(_folders.Paths.DataRoot);
    }

    [Test]
    public void CreateHost_Throws_WhenAnotherInstanceHoldsTheLock()
    {
        // Arrange
        var protection = ProtectionReturning(new DataRootUnchanged());
        using var first = CreateHost(protection);

        // Act
        var second = () => CreateHost(protection);

        // Assert
        second.ShouldThrow<InvalidOperationException>();
    }

    private SingleInstanceHost CreateHost(IDataRootProtection protection) =>
        ServiceStartup.CreateHost([], _folders.Paths, new RedirectionGuardEnabled(), protection);

    private static IDataRootProtection ProtectionReturning(DataRootOutcome outcome)
    {
        var protection = Substitute.For<IDataRootProtection>();
        protection.Protect(Arg.Any<string>()).Returns(new DataRootProtectionResult(outcome, false));
        return protection;
    }
}
