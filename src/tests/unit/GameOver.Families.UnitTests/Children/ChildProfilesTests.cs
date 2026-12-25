using GameOver.BuildingBlocks.Application.Data;
using GameOver.Families.Application.Children;
using GameOver.Families.Domain.Children;

namespace GameOver.Families.UnitTests.Children;

public sealed class ChildProfilesTests
{
    private IReadRepository<ChildProfile> _children = null!;
    private ChildProfiles _profiles = null!;

    [SetUp]
    public void SetUp()
    {
        _children = Substitute.For<IReadRepository<ChildProfile>>();
        _profiles = new ChildProfiles(_children);
    }

    [Test]
    public async Task FindFamily_ReturnsFamily_WhenChildExists()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var child = ChildProfile.Create(familyId, "Anna", "fox").Value.ShouldBeOfType<ChildProfile>();
        _children.GetById(child.Id, Cancellation).Returns(child);

        // Act
        var found = await _profiles.FindFamily(child.Id, Cancellation);

        // Assert
        found.ShouldBe(familyId);
    }

    [Test]
    public async Task FindFamily_ReturnsNull_WhenChildIsUnknown()
    {
        // Act
        var found = await _profiles.FindFamily(Guid.NewGuid(), Cancellation);

        // Assert
        found.ShouldBeNull();
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;
}
