using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Domain.Children;

namespace GameOver.Families.UnitTests.Children;

[TestFixture]
public sealed class ChildProfileTests
{
    [Test]
    public void Create_ReturnsChild_WhenNameAndAvatarAreValid()
    {
        // Arrange
        var familyId = Guid.NewGuid();

        // Act
        var result = ChildProfile.Create(familyId, " Anna ", "fox");

        // Assert
        var child = result.Value.ShouldBeOfType<ChildProfile>();
        child.FamilyId.ShouldBe(familyId);
        child.DisplayName.ShouldBe("Anna");
        child.Avatar.ShouldBe("fox");
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Create_ReturnsValidationError_WhenNameIsInvalid(string name)
    {
        // Arrange
        var familyId = Guid.NewGuid();

        // Act
        var result = ChildProfile.Create(familyId, name, null);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [TestCase("A", TestName = "Create_AcceptsName_WhenNameHasOneCharacter")]
    [TestCase("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", TestName = "Create_AcceptsName_WhenNameHas40Characters")]
    public void Create_AcceptsName_WhenNameHasValidLength(string name)
    {
        // Arrange
        var familyId = Guid.NewGuid();

        // Act
        var result = ChildProfile.Create(familyId, name, "fox");

        // Assert
        result.Value.ShouldBeOfType<ChildProfile>().DisplayName.ShouldBe(name);
    }

    [Test]
    public void Create_AcceptsNullAvatar_WhenAvatarIsNull()
    {
        // Arrange
        var familyId = Guid.NewGuid();

        // Act
        var result = ChildProfile.Create(familyId, "Anna", null);

        // Assert
        result.Value.ShouldBeOfType<ChildProfile>().Avatar.ShouldBeNull();
    }

    [TestCase("")]
    [TestCase("Fox")]
    [TestCase("fox cub")]
    [TestCase("fox\n")]
    [TestCase("\u043b\u0438\u0441")]
    [TestCase("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Create_ReturnsValidationError_WhenAvatarIsInvalid(string avatar)
    {
        // Arrange
        var familyId = Guid.NewGuid();

        // Act
        var result = ChildProfile.Create(familyId, "Anna", avatar);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Create_AcceptsAvatar_WhenAvatarHas32Characters()
    {
        // Arrange
        var avatar = new string('a', 32);

        // Act
        var result = ChildProfile.Create(Guid.NewGuid(), "Anna", avatar);

        // Assert
        result.Value.ShouldBeOfType<ChildProfile>().Avatar.ShouldBe(avatar);
    }

    [Test]
    public void Update_ReplacesNameAndAvatar_WhenValuesAreValid()
    {
        // Arrange
        var child = CreateChild();

        // Act
        var result = child.Update(" Annie ", "owl-2");

        // Assert
        result.Value.ShouldBeSameAs(child);
        child.DisplayName.ShouldBe("Annie");
        child.Avatar.ShouldBe("owl-2");
    }

    [Test]
    public void Update_ClearsAvatar_WhenAvatarIsNull()
    {
        // Arrange
        var child = CreateChild();

        // Act
        var result = child.Update("Anna", null);

        // Assert
        result.Value.ShouldBeOfType<ChildProfile>().Avatar.ShouldBeNull();
    }

    [Test]
    public void Update_KeepsValues_WhenNameIsInvalid()
    {
        // Arrange
        var child = CreateChild();

        // Act
        var result = child.Update(string.Empty, "owl");

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
        child.DisplayName.ShouldBe("Anna");
        child.Avatar.ShouldBe("fox");
    }

    [Test]
    public void Update_KeepsValues_WhenAvatarIsInvalid()
    {
        // Arrange
        var child = CreateChild();

        // Act
        var result = child.Update("Annie", "owl\n");

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
        child.DisplayName.ShouldBe("Anna");
        child.Avatar.ShouldBe("fox");
    }

    [Test]
    public void MarkRemoved_RaisesRemovedEvent_WhenCalled()
    {
        // Arrange
        var child = CreateChild();

        // Act
        child.MarkRemoved();

        // Assert
        child
            .DomainEvents.ShouldHaveSingleItem()
            .ShouldBe(new ChildProfileRemovedDomainEvent(child.FamilyId, child.Id));
    }

    private static ChildProfile CreateChild() =>
        ChildProfile.Create(Guid.NewGuid(), "Anna", "fox").Value.ShouldBeOfType<ChildProfile>();
}
