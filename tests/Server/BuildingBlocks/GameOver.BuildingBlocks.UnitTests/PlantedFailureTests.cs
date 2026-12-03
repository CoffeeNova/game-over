namespace GameOver.BuildingBlocks.UnitTests;

// Temporary: proves the CI workflow fails on a failing test. Reverted before merge.
public sealed class PlantedFailureTests
{
    [Test]
    public void Planted_Fails_WhenCiChecksFailures()
    {
        // Arrange
        const int Actual = 1;

        // Act
        var result = Actual + 0;

        // Assert
        result.ShouldBe(2);
    }
}
