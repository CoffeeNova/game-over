using GameOver.BuildingBlocks.Domain;

namespace GameOver.BuildingBlocks.UnitTests.Domain;

public sealed class AggregateRootTests
{
    [Test]
    public void RaiseDomainEvent_AddsEvent_WhenCalled()
    {
        // Arrange
        var aggregate = new TestAggregate();
        var domainEvent = new TestEvent();

        // Act
        aggregate.Raise(domainEvent);

        // Assert
        aggregate.DomainEvents.ShouldHaveSingleItem().ShouldBe(domainEvent);
    }

    [Test]
    public void ClearDomainEvents_RemovesAllEvents_WhenEventsWereRaised()
    {
        // Arrange
        var aggregate = new TestAggregate();
        aggregate.Raise(new TestEvent());
        aggregate.Raise(new TestEvent());

        // Act
        aggregate.ClearDomainEvents();

        // Assert
        aggregate.DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public void Constructor_AssignsVersion7Id_WhenCreated()
    {
        // Act
        var aggregate = new TestAggregate();

        // Assert
        aggregate.Id.Version.ShouldBe(7);
    }

    private sealed class TestAggregate : AggregateRoot
    {
        public void Raise(IDomainEvent domainEvent) => RaiseDomainEvent(domainEvent);
    }

    private sealed record TestEvent : IDomainEvent;
}
