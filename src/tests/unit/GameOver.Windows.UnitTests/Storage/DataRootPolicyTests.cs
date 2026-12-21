using GameOver.Windows.Application.Storage;

namespace GameOver.Windows.UnitTests.Storage;

public class DataRootPolicyTests
{
    [Test]
    public void Decide_ReturnsCreate_WhenRootIsMissing()
    {
        // Act
        var action = DataRootPolicy.Decide(new DataRootFacts(false, false, false, false));

        // Assert
        action.ShouldBeOfType<CreateDataRoot>();
    }

    [Test]
    public void Decide_ReturnsRecreateForReparsePoint_WhenRootIsReparsePoint()
    {
        // Act
        var action = DataRootPolicy.Decide(new DataRootFacts(true, true, true, true));

        // Assert
        action.ShouldBeOfType<RecreateDataRoot>().Reason.ShouldBe(RecreateReason.ReparsePoint);
    }

    [Test]
    public void Decide_ReturnsRecreateForNotDirectory_WhenRootIsFile()
    {
        // Act
        var action = DataRootPolicy.Decide(new DataRootFacts(true, false, false, true));

        // Assert
        action.ShouldBeOfType<RecreateDataRoot>().Reason.ShouldBe(RecreateReason.NotDirectory);
    }

    [Test]
    public void Decide_ReturnsRecreateForForeignOwner_WhenOwnerIsNotTrusted()
    {
        // Act
        var action = DataRootPolicy.Decide(new DataRootFacts(true, true, false, false));

        // Assert
        action.ShouldBeOfType<RecreateDataRoot>().Reason.ShouldBe(RecreateReason.ForeignOwner);
    }

    [Test]
    public void Decide_ReturnsSanitize_WhenOwnerIsTrusted()
    {
        // Act
        var action = DataRootPolicy.Decide(new DataRootFacts(true, true, false, true));

        // Assert
        action.ShouldBeOfType<SanitizeDataRoot>();
    }
}
