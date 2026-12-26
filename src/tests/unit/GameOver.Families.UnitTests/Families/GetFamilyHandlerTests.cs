using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Children;
using GameOver.Families.Application.Children.Models;
using GameOver.Families.Application.Families.GetFamily;
using GameOver.Families.Application.Families.Models;
using GameOver.Families.Domain.Children;
using GameOver.Families.Domain.Families;
using GameOver.Identity.Contracts.Parents;

namespace GameOver.Families.UnitTests.Families;

[TestFixture]
public sealed class GetFamilyHandlerTests
{
    private readonly Guid _ownerId = Guid.NewGuid();
    private IReadRepository<Family> _families = null!;
    private IReadRepository<ChildProfile> _children = null!;
    private IParentProfiles _profiles = null!;
    private Family _family = null!;
    private GetFamilyHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _family = Family.Create("Smith", "Europe/Berlin", _ownerId).Value.ShouldBeOfType<Family>();
        _families = Substitute.For<IReadRepository<Family>>();
        _children = Substitute.For<IReadRepository<ChildProfile>>();
        _profiles = Substitute.For<IParentProfiles>();
        _handler = new GetFamilyHandler(_families, _profiles, _children);
    }

    [Test]
    public async Task Handle_ReturnsMembersWithNullProfile_WhenProfileIsMissing()
    {
        // Arrange
        _families.GetById(_family.Id, CancellationToken).Returns(_family);
        _profiles.List(Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken).Returns([]);

        // Act
        var result = await _handler.Handle(new GetFamilyQuery(_family.Id), CancellationToken);

        // Assert
        var model = result.Value.ShouldBeOfType<FamilyModel>();
        var member = model.Members.ShouldHaveSingleItem();
        member.ParentId.ShouldBe(_ownerId);
        member.Role.ShouldBe(FamilyRole.Owner);
        member.Login.ShouldBeNull();
        member.Email.ShouldBeNull();
    }

    [Test]
    public async Task Handle_ReturnsProfileOfMember_WhenProfileExists()
    {
        // Arrange
        _families.GetById(_family.Id, CancellationToken).Returns(_family);
        _profiles
            .List(Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken)
            .Returns([new ParentProfileModel(_ownerId, "login", "owner@example.com")]);

        // Act
        var result = await _handler.Handle(new GetFamilyQuery(_family.Id), CancellationToken);

        // Assert
        var member = result.Value.ShouldBeOfType<FamilyModel>().Members.ShouldHaveSingleItem();
        member.Login.ShouldBe("login");
        member.Email.ShouldBe("owner@example.com");
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenFamilyIsNotVisible()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        _families.GetById(familyId, CancellationToken).Returns((Family?)null);

        // Act
        var result = await _handler.Handle(new GetFamilyQuery(familyId), CancellationToken);

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        await _profiles.DidNotReceiveWithAnyArgs().List(default!, default);
    }

    [Test]
    public async Task Handle_ReturnsChildren_WhenFamilyHasChildProfiles()
    {
        // Arrange
        var child = new ChildProfileModel(Guid.NewGuid(), "Anna", "fox");
        _families.GetById(_family.Id, CancellationToken).Returns(_family);
        _profiles.List(Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken).Returns([]);
        _children.List(Arg.Any<ChildProfilesOfFamily>(), CancellationToken).Returns([child]);

        // Act
        var result = await _handler.Handle(new GetFamilyQuery(_family.Id), CancellationToken);

        // Assert
        result.Value.ShouldBeOfType<FamilyModel>().Children.ShouldHaveSingleItem().ShouldBe(child);
    }

    [Test]
    public async Task Handle_RequestsProfilesOfFamilyMembersOnly_WhenFamilyIsFound()
    {
        // Arrange
        _families.GetById(_family.Id, CancellationToken).Returns(_family);
        _profiles.List(Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken).Returns([]);

        // Act
        await _handler.Handle(new GetFamilyQuery(_family.Id), CancellationToken);

        // Assert
        await _profiles
            .Received(1)
            .List(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { _ownerId })), CancellationToken);
    }

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;
}
