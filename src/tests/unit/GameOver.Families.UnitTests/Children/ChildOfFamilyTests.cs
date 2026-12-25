using GameOver.Families.Application.Children;
using GameOver.Families.Domain.Children;

namespace GameOver.Families.UnitTests.Children;

public sealed class ChildOfFamilyTests
{
    private readonly ChildProfile _child = ChildProfile
        .Create(Guid.NewGuid(), "Anna", "fox")
        .Value.ShouldBeOfType<ChildProfile>();

    [Test]
    public void IsSatisfiedBy_ReturnsTrue_WhenChildAndFamilyMatch()
    {
        // Act
        var satisfied = new ChildOfFamily(_child.FamilyId, _child.Id).IsSatisfiedBy(_child);

        // Assert
        satisfied.ShouldBeTrue();
    }

    [Test]
    public void IsSatisfiedBy_ReturnsFalse_WhenFamilyDiffers()
    {
        // Act
        var satisfied = new ChildOfFamily(Guid.NewGuid(), _child.Id).IsSatisfiedBy(_child);

        // Assert
        satisfied.ShouldBeFalse();
    }

    [Test]
    public void IsSatisfiedBy_ReturnsFalse_WhenChildDiffers()
    {
        // Act
        var satisfied = new ChildOfFamily(_child.FamilyId, Guid.NewGuid()).IsSatisfiedBy(_child);

        // Assert
        satisfied.ShouldBeFalse();
    }
}
