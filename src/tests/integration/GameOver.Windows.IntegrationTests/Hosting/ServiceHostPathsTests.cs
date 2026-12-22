using GameOver.Windows.Service.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

public class ServiceHostPathsTests
{
    [Test]
    public void ForMachine_ReturnsDataFolderInProgramFiles_WhenProcessIs64Bit()
    {
        // Arrange
        var programFiles = Environment.GetEnvironmentVariable("ProgramW6432")!;

        // Act
        var paths = ServiceHostPaths.ForMachine();

        // Assert
        paths.DataRoot.ShouldBe(Path.Combine(programFiles, "GameOver", "data"));
    }
}
