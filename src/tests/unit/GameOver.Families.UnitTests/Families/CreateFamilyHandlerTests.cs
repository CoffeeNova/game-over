using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Callers;
using GameOver.Families.Application.Families;
using GameOver.Families.Application.Families.CreateFamily;
using GameOver.Families.Application.Families.Models;
using GameOver.Families.Domain.Families;
using GameOver.Identity.Contracts.Parents;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Families.UnitTests.Families;

[TestFixture]
public sealed class CreateFamilyHandlerTests
{
    private const string ValidName = "Smith";
    private const string ValidTimeZone = "Europe/Berlin";

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    private readonly Guid _parentId = Guid.NewGuid();
    private IFamilyCreationLock _lock = null!;
    private IFamilyMemberships _memberships = null!;
    private IRepository<Family> _families = null!;
    private IParentProfiles _profiles = null!;
    private ICallerContext _caller = null!;
    private CreateFamilyHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _lock = Substitute.For<IFamilyCreationLock>();
        _memberships = Substitute.For<IFamilyMemberships>();
        _memberships.ListFamilyIdsOfParent(_parentId, CancellationToken).Returns([]);
        _families = Substitute.For<IRepository<Family>>();
        _profiles = Substitute.For<IParentProfiles>();
        _profiles
            .List(Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken)
            .Returns([new ParentProfileModel(_parentId, "login", "parent@example.com")]);
        _caller = Substitute.For<ICallerContext>();
        _caller.Caller.Returns(new ParentCaller(_parentId));
        _handler = new CreateFamilyHandler(
            _lock,
            _memberships,
            _families,
            _profiles,
            _caller,
            new FakeLogger<CreateFamilyHandler>()
        );
    }

    [Test]
    public async Task Handle_ReturnsConflict_WhenParentAlreadyHasFamily()
    {
        // Arrange
        _memberships.ListFamilyIdsOfParent(_parentId, CancellationToken).Returns([Guid.NewGuid()]);

        // Act
        var result = await _handler.Handle(new CreateFamilyCommand(ValidName, ValidTimeZone), CancellationToken);

        // Assert
        result.Value.ShouldBeOfType<ConflictError>();
        _families.DidNotReceiveWithAnyArgs().Add(default!);
        Received.InOrder(() =>
        {
            _lock.Acquire(_parentId, CancellationToken);
            _memberships.ListFamilyIdsOfParent(_parentId, CancellationToken);
        });
    }

    [Test]
    public async Task Handle_AddsFamily_WhenParentHasNoFamily()
    {
        // Arrange
        var command = new CreateFamilyCommand(" Smith ", ValidTimeZone);

        // Act
        var result = await _handler.Handle(command, CancellationToken);

        // Assert
        var model = result.Value.ShouldBeOfType<FamilyModel>();
        model.Name.ShouldBe("Smith");
        model.TimeZone.ShouldBe(ValidTimeZone);
        model.Children.ShouldBeEmpty();
        var member = model.Members.ShouldHaveSingleItem();
        member.ParentId.ShouldBe(_parentId);
        member.Role.ShouldBe(FamilyRole.Owner);
        member.Login.ShouldBe("login");
        member.Email.ShouldBe("parent@example.com");
        _families.Received(1).Add(Arg.Is<Family>(family => family.Id == model.Id && family.Name == "Smith"));
    }

    [Test]
    public async Task Handle_ReturnsValidationError_WhenNameIsInvalid()
    {
        // Arrange
        var command = new CreateFamilyCommand("   ", ValidTimeZone);

        // Act
        var result = await _handler.Handle(command, CancellationToken);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
        _families.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Test]
    public async Task Handle_ReturnsMemberWithNullProfile_WhenProfileIsMissing()
    {
        // Arrange
        _profiles.List(Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken).Returns([]);

        // Act
        var result = await _handler.Handle(new CreateFamilyCommand(ValidName, ValidTimeZone), CancellationToken);

        // Assert
        var member = result.Value.ShouldBeOfType<FamilyModel>().Members.ShouldHaveSingleItem();
        member.Login.ShouldBeNull();
        member.Email.ShouldBeNull();
    }

    [Test]
    public async Task Handle_Throws_WhenCallerIsNotParent()
    {
        // Arrange
        _caller.Caller.Returns(new DeviceCaller(Guid.NewGuid()));

        // Act
        var act = async () =>
            await _handler.Handle(new CreateFamilyCommand(ValidName, ValidTimeZone), CancellationToken);

        // Assert
        await act.ShouldThrowAsync<InvalidOperationException>();
        await _lock.DidNotReceiveWithAnyArgs().Acquire(default, default);
    }
}
