namespace GameOver.QualityTests.Inspection;

[TestFixture]
public class SdkToolsetTests
{
    private static readonly string _sdkRoot = Path.Combine("dotnet", "sdk");

    [Test]
    public void MsBuildPath_ReturnsMsBuildOfSelectedSdk_WhenSeveralSdksAreListed()
    {
        // Arrange
        var listSdks = $"10.0.102 [{_sdkRoot}]\r\n11.0.100-preview.6 [{_sdkRoot}]\r\n11.0.100 [{_sdkRoot}]\r\n";

        // Act
        var path = SdkToolset.MsBuildPath("11.0.100\n", listSdks);

        // Assert
        path.ShouldBe(Path.Combine(_sdkRoot, "11.0.100", "MSBuild.dll"));
    }

    [Test]
    public void MsBuildPath_Throws_WhenSelectedSdkIsNotListed()
    {
        // Arrange
        var listSdks = $"10.0.102 [{_sdkRoot}]";

        // Act
        var act = () => SdkToolset.MsBuildPath("11.0.100", listSdks);

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }
}
