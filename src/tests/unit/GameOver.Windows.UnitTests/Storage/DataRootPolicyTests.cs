using GameOver.Windows.Application.Storage;

namespace GameOver.Windows.UnitTests.Storage;

public class DataRootPolicyTests
{
    private static readonly DataRootFacts _protectedRoot = new(
        Exists: true,
        IsDirectory: true,
        IsReparsePoint: false,
        OwnerIsTrusted: true,
        HasProtectedAcl: true
    );

    [Test]
    public void Decide_ReturnsCreate_WhenRootIsMissing()
    {
        // Act
        var action = DataRootPolicy.Decide(DataRootFacts.Missing);

        // Assert
        action.ShouldBeOfType<CreateDataRoot>();
    }

    [Test]
    public void Decide_ReturnsUse_WhenRootIsProtected()
    {
        // Act
        var action = DataRootPolicy.Decide(_protectedRoot);

        // Assert
        action.ShouldBeOfType<UseDataRoot>();
    }

    [Test]
    public void Decide_RejectsReparsePoint_WhenRootIsReparsePoint()
    {
        // Act
        var action = DataRootPolicy.Decide(_protectedRoot with { IsReparsePoint = true });

        // Assert
        action.ShouldBeOfType<RejectDataRoot>().Defect.ShouldBe(DataRootDefect.ReparsePoint);
    }

    [Test]
    public void Decide_RejectsNotDirectory_WhenRootIsFile()
    {
        // Act
        var action = DataRootPolicy.Decide(_protectedRoot with { IsDirectory = false });

        // Assert
        action.ShouldBeOfType<RejectDataRoot>().Defect.ShouldBe(DataRootDefect.NotDirectory);
    }

    [Test]
    public void Decide_RejectsForeignOwner_WhenOwnerIsNotTrusted()
    {
        // Act
        var action = DataRootPolicy.Decide(_protectedRoot with { OwnerIsTrusted = false });

        // Assert
        action.ShouldBeOfType<RejectDataRoot>().Defect.ShouldBe(DataRootDefect.ForeignOwner);
    }

    [Test]
    public void Decide_RejectsChangedPermissions_WhenAclIsNotProtected()
    {
        // Act
        var action = DataRootPolicy.Decide(_protectedRoot with { HasProtectedAcl = false });

        // Assert
        action.ShouldBeOfType<RejectDataRoot>().Defect.ShouldBe(DataRootDefect.PermissionsChanged);
    }
}
