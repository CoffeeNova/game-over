using GameOver.Windows.Application.Storage;

namespace GameOver.Windows.UnitTests.Storage;

public class DataRootOutcomeTextTests
{
    [Test]
    public void Describe_ReturnsCreated_WhenOutcomeIsDataRootCreated()
    {
        // Act
        var text = new DataRootCreated().Describe();

        // Assert
        text.ShouldBe("created");
    }

    [Test]
    public void Describe_ReturnsRepaired_WhenOutcomeIsDataRootRepaired()
    {
        // Act
        var text = new DataRootRepaired().Describe();

        // Assert
        text.ShouldBe("repaired");
    }

    [Test]
    public void Describe_ReturnsUnchanged_WhenOutcomeIsDataRootUnchanged()
    {
        // Act
        var text = new DataRootUnchanged().Describe();

        // Assert
        text.ShouldBe("unchanged");
    }

    [Test]
    public void Describe_ReturnsForeignEntriesRemoved_WhenOutcomeIsDataRootForeignEntriesRemoved()
    {
        // Act
        var text = new DataRootForeignEntriesRemoved().Describe();

        // Assert
        text.ShouldBe("repaired (foreign entries removed)");
    }

    [TestCase(RecreateReason.ReparsePoint, "recreated (reparse point)")]
    [TestCase(RecreateReason.NotDirectory, "recreated (not a directory)")]
    [TestCase(RecreateReason.ForeignOwner, "recreated (foreign owner)")]
    public void Describe_ReturnsRecreatedWithReason_WhenOutcomeIsDataRootRecreated(
        RecreateReason reason,
        string expected
    )
    {
        // Act
        var text = new DataRootRecreated(reason).Describe();

        // Assert
        text.ShouldBe(expected);
    }

    [TestCase(RecreateReason.ReparsePoint, "reparse point")]
    [TestCase(RecreateReason.NotDirectory, "not a directory")]
    [TestCase(RecreateReason.ForeignOwner, "foreign owner")]
    public void Describe_ReturnsReasonText_WhenReasonIsGiven(RecreateReason reason, string expected)
    {
        // Act
        var text = reason.Describe();

        // Assert
        text.ShouldBe(expected);
    }
}
