using GameOver.BuildingBlocks.Application.Events;
using GameOver.Devices.Application.Bootstrap;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Devices.Domain.Accounts;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class DeviceAccountTests
{
    private readonly Guid _childId = Guid.NewGuid();
    private DeviceAccount _account = null!;

    [SetUp]
    public void SetUp() =>
        _account = DeviceAccount.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new AccountReport("S-1-5-21-1-2-3-1001", "Masha", false)
        );

    [Test]
    public void Unmap_RaisesEvent_WhenAccountIsMapped()
    {
        // Arrange
        _account.MapTo(_childId);

        // Act
        _account.Unmap();

        // Assert
        _account.DomainEvents.ShouldHaveSingleItem().ShouldBe(Unmapped(_childId));
    }

    [Test]
    public void MapTo_RaisesEventForPreviousChild_WhenChildChanges()
    {
        // Arrange
        _account.MapTo(_childId);

        // Act
        _account.MapTo(Guid.NewGuid());

        // Assert
        _account.DomainEvents.ShouldHaveSingleItem().ShouldBe(Unmapped(_childId));
    }

    [Test]
    public void MapTo_RaisesNoEvent_WhenChildIsSame()
    {
        // Arrange
        _account.MapTo(_childId);

        // Act
        _account.MapTo(_childId);

        // Assert
        _account.DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public void MapTo_RaisesNoEvent_WhenAccountWasUnmapped()
    {
        // Act
        _account.MapTo(_childId);

        // Assert
        _account.DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public void Unmap_RaisesNoEvent_WhenAccountIsUnmapped()
    {
        // Act
        _account.Unmap();

        // Assert
        _account.DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public void MarkRemoved_RaisesNoEvent_WhenAccountIsMapped()
    {
        // Arrange
        _account.MapTo(_childId);

        // Act
        _account.MarkRemoved(DateTimeOffset.UtcNow);

        // Assert
        _account.DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public void AddDevicesApplication_DeclaresChildAccountUnmapped_WhenRegistered()
    {
        // Arrange
        _account.MapTo(_childId);
        _account.Unmap();
        var domainEvent = _account.DomainEvents.ShouldHaveSingleItem();

        // Act
        using var provider = new ServiceCollection().AddDevicesApplication().BuildServiceProvider();

        // Assert
        var declaration = provider.GetServices<IIntegrationEventDeclaration>().ShouldHaveSingleItem();
        declaration.Name.ShouldBe("devices.child-account-unmapped");
        declaration.DomainEventType.ShouldBe(domainEvent.GetType());
        declaration.Map(domainEvent).ShouldBe(new ChildAccountUnmapped(_account.FamilyId, _account.DeviceId, _childId));
    }

    private AccountUnmappedDomainEvent Unmapped(Guid childId) => new(_account.FamilyId, _account.DeviceId, childId);
}
