using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Domain.Families;

namespace GameOver.Families.UnitTests.Families;

[TestFixture]
public sealed class FamilyTests
{
    private const string ValidTimeZone = "Europe/Berlin";

    [Test]
    public void Create_ReturnsFamilyWithOwner_WhenInputIsValid()
    {
        // Arrange
        var parentId = Guid.CreateVersion7();

        // Act
        var result = Family.Create("Smith", ValidTimeZone, parentId);

        // Assert
        var family = result.Value.ShouldBeOfType<Family>();
        family.Name.ShouldBe("Smith");
        family.TimeZone.ShouldBe(ValidTimeZone);
        family.FamilyId.ShouldBe(family.Id);
        var member = family.Members.ShouldHaveSingleItem();
        member.Role.ShouldBe(FamilyRole.Owner);
        member.ParentId.ShouldBe(parentId);
        member.FamilyId.ShouldBe(family.Id);
    }

    [Test]
    public void Create_TrimsName_WhenNameHasSurroundingSpaces()
    {
        // Act
        var result = Family.Create(" Smith ", ValidTimeZone, Guid.CreateVersion7());

        // Assert
        result.Value.ShouldBeOfType<Family>().Name.ShouldBe("Smith");
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Create_ReturnsValidationError_WhenNameIsEmptyAfterTrim(string name)
    {
        // Act
        var result = Family.Create(name, ValidTimeZone, Guid.CreateVersion7());

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Create_ReturnsValidationError_WhenNameIsLongerThan60()
    {
        // Act
        var result = Family.Create(new string('a', Family.NameMaxLength + 1), ValidTimeZone, Guid.CreateVersion7());

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Create_ReturnsFamily_WhenNameHasExactly60Characters()
    {
        // Act
        var result = Family.Create(new string('a', Family.NameMaxLength), ValidTimeZone, Guid.CreateVersion7());

        // Assert
        result.Value.ShouldBeOfType<Family>();
    }

    [Test]
    public void Create_ReturnsValidationError_WhenTimeZoneIsUnknown()
    {
        // Act
        var result = Family.Create("Smith", "Not/AZone", Guid.CreateVersion7());

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Create_ReturnsValidationError_WhenTimeZoneIsWindowsId()
    {
        // Act
        var result = Family.Create("Smith", "Pacific Standard Time", Guid.CreateVersion7());

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Create_ReturnsValidationError_WhenTimeZoneIsLongerThan64()
    {
        // Act
        var result = Family.Create("Smith", new string('a', Family.TimeZoneMaxLength + 1), Guid.CreateVersion7());

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }
}
