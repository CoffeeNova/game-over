using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Bootstrap;
using GameOver.Families.Application.Children.AddChild;
using GameOver.Families.Application.Children.GetChild;
using GameOver.Families.Application.Children.Models;
using GameOver.Families.Application.Children.RemoveChild;
using GameOver.Families.Application.Children.UpdateChild;
using GameOver.Families.Contracts.Children;
using GameOver.Families.Domain.Children;
using GameOver.Families.Domain.Families;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Families.UnitTests.Children;

[TestFixture]
public sealed class ChildHandlerTests
{
    private IReadRepository<Family> _families = null!;
    private IRepository<ChildProfile> _children = null!;
    private IReadRepository<ChildProfile> _readChildren = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [SetUp]
    public void SetUp()
    {
        _families = Substitute.For<IReadRepository<Family>>();
        _children = Substitute.For<IRepository<ChildProfile>>();
        _readChildren = Substitute.For<IReadRepository<ChildProfile>>();
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenAddChildFamilyIsNotVisible()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        _families.Any(Arg.Any<ISpecification<Family>>(), Cancellation).Returns(false);

        // Act
        var result = await AddHandler().Handle(new AddChildCommand(familyId, "Anna", null), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        _children.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Test]
    public async Task Handle_AddsChild_WhenFamilyIsVisible()
    {
        // Arrange
        var family = VisibleFamily();

        // Act
        var result = await AddHandler().Handle(new AddChildCommand(family.Id, " Anna ", "fox"), Cancellation);

        // Assert
        var model = result.Value.ShouldBeOfType<ChildProfileModel>();
        _children
            .Received(1)
            .Add(
                Arg.Is<ChildProfile>(child =>
                    child.Id == model.Id
                    && child.FamilyId == family.Id
                    && child.DisplayName == "Anna"
                    && child.Avatar == "fox"
                )
            );
    }

    [Test]
    public async Task Handle_ReturnsValidationError_WhenAddChildNameIsInvalid()
    {
        // Arrange
        var family = VisibleFamily();

        // Act
        var result = await AddHandler().Handle(new AddChildCommand(family.Id, string.Empty, null), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
        _children.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenGetChildFamilyDiffersFromRoute()
    {
        // Arrange
        var child = CreateChild();
        _readChildren.FirstOrDefault(Matching(child), Cancellation).Returns(child);

        // Act
        var result = await new GetChildHandler(_readChildren).Handle(
            new GetChildQuery(Guid.NewGuid(), child.Id),
            Cancellation
        );

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
    }

    [Test]
    public async Task Handle_ReturnsChild_WhenGetChildFamilyMatchesRoute()
    {
        // Arrange
        var child = CreateChild();
        _readChildren.FirstOrDefault(Matching(child), Cancellation).Returns(child);

        // Act
        var result = await new GetChildHandler(_readChildren).Handle(
            new GetChildQuery(child.FamilyId, child.Id),
            Cancellation
        );

        // Assert
        result.Value.ShouldBe(new ChildProfileModel(child.Id, "Anna", "fox"));
    }

    [Test]
    public async Task Handle_UpdatesChild_WhenUpdateChildFamilyMatchesRoute()
    {
        // Arrange
        var child = CreateChild();
        _children.FirstOrDefault(Matching(child), Cancellation).Returns(child);
        var handler = new UpdateChildHandler(_children, new FakeLogger<UpdateChildHandler>());

        // Act
        var result = await handler.Handle(
            new UpdateChildCommand(child.FamilyId, child.Id, "Annie", null),
            Cancellation
        );

        // Assert
        result.Value.ShouldBe(new ChildProfileModel(child.Id, "Annie", null));
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenUpdateChildFamilyDiffersFromRoute()
    {
        // Arrange
        var child = CreateChild();
        _children.FirstOrDefault(Matching(child), Cancellation).Returns(child);
        var handler = new UpdateChildHandler(_children, new FakeLogger<UpdateChildHandler>());

        // Act
        var result = await handler.Handle(
            new UpdateChildCommand(Guid.NewGuid(), child.Id, "Annie", null),
            Cancellation
        );

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        child.DisplayName.ShouldBe("Anna");
        child.Avatar.ShouldBe("fox");
    }

    [Test]
    public async Task Handle_RemovesChildAndRaisesEvent_WhenChildExists()
    {
        // Arrange
        var child = CreateChild();
        _children.FirstOrDefault(Matching(child), Cancellation).Returns(child);

        // Act
        var result = await RemoveHandler().Handle(new RemoveChildCommand(child.FamilyId, child.Id), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<ChildRemoved>();
        _children.Received(1).Remove(child);
        child
            .DomainEvents.ShouldHaveSingleItem()
            .ShouldBe(new ChildProfileRemovedDomainEvent(child.FamilyId, child.Id));
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenChildToRemoveIsMissing()
    {
        // Arrange
        var childId = Guid.NewGuid();

        // Act
        var result = await RemoveHandler().Handle(new RemoveChildCommand(Guid.NewGuid(), childId), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        _children.DidNotReceiveWithAnyArgs().Remove(default!);
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenRemoveChildFamilyDiffersFromRoute()
    {
        // Arrange
        var child = CreateChild();
        _children.FirstOrDefault(Matching(child), Cancellation).Returns(child);

        // Act
        var result = await RemoveHandler().Handle(new RemoveChildCommand(Guid.NewGuid(), child.Id), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        _children.DidNotReceiveWithAnyArgs().Remove(default!);
        child.DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public void AddFamiliesApplication_DeclaresChildProfileRemoved_WhenRegistered()
    {
        // Arrange
        var removed = new ChildProfileRemovedDomainEvent(Guid.NewGuid(), Guid.NewGuid());

        // Act
        using var provider = new ServiceCollection().AddFamiliesApplication().BuildServiceProvider();

        // Assert
        var declaration = provider.GetServices<IIntegrationEventDeclaration>().ShouldHaveSingleItem();
        declaration.Name.ShouldBe("families.child-profile-removed");
        declaration.DomainEventType.ShouldBe(typeof(ChildProfileRemovedDomainEvent));
        declaration.Map(removed).ShouldBe(new ChildProfileRemoved(removed.FamilyId, removed.ChildId));
    }

    private AddChildHandler AddHandler() => new(_families, _children, new FakeLogger<AddChildHandler>());

    private RemoveChildHandler RemoveHandler() => new(_children, new FakeLogger<RemoveChildHandler>());

    private Family VisibleFamily()
    {
        var family = Family.Create("Smith", "Europe/Berlin", Guid.NewGuid()).Value.ShouldBeOfType<Family>();
        _families.Any(Arg.Any<ISpecification<Family>>(), Cancellation).Returns(true);
        return family;
    }

    private static ISpecification<ChildProfile> Matching(ChildProfile child) =>
        Arg.Is<ISpecification<ChildProfile>>(specification => specification.IsSatisfiedBy(child));

    private static ChildProfile CreateChild() =>
        ChildProfile.Create(Guid.NewGuid(), "Anna", "fox").Value.ShouldBeOfType<ChildProfile>();
}
