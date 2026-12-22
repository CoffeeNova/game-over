using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Accounts.MapAccount;
using GameOver.Devices.Domain.Accounts;
using GameOver.Families.Contracts.Children;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class MapAccountHandlerTests
{
    private readonly Guid _childId = Guid.NewGuid();
    private DeviceAccount _account = null!;
    private IRepository<DeviceAccount> _accounts = null!;
    private IChildProfiles _children = null!;
    private MapAccountHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _account = DeviceAccount.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new AccountReport("S-1-5-21-1-2-3-1001", "Masha", false)
        );
        _accounts = Substitute.For<IRepository<DeviceAccount>>();
        _accounts.GetById(_account.Id, Cancellation).Returns(_account);
        _children = Substitute.For<IChildProfiles>();
        _children.Exists(_account.FamilyId, _childId, Cancellation).Returns(true);
        _handler = new MapAccountHandler(_accounts, _children, NullLogger<MapAccountHandler>.Instance);
    }

    [Test]
    public async Task Handle_MapsAccount_WhenChildExistsInAccountFamily()
    {
        // Act
        var result = await Map(_childId);

        // Assert
        result.Value.ShouldBeOfType<AccountMappingSaved>();
        _account.ChildId.ShouldBe(_childId);
        await _children.Received(1).Exists(_account.FamilyId, _childId, Cancellation);
    }

    [Test]
    public async Task Handle_ReplacesMapping_WhenAccountIsMappedToOtherChild()
    {
        // Arrange
        _account.MapTo(Guid.NewGuid());

        // Act
        await Map(_childId);

        // Assert
        _account.ChildId.ShouldBe(_childId);
    }

    [Test]
    public async Task Handle_UnmapsAccount_WhenChildIdIsNull()
    {
        // Arrange
        _account.MapTo(_childId);

        // Act
        var result = await Map(childId: null);

        // Assert
        result.Value.ShouldBeOfType<AccountMappingSaved>();
        _account.ChildId.ShouldBeNull();
        _children.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_KeepsMapping_WhenRequestIsRepeated()
    {
        // Arrange
        await Map(_childId);

        // Act
        var result = await Map(_childId);

        // Assert
        result.Value.ShouldBeOfType<AccountMappingSaved>();
        _account.ChildId.ShouldBe(_childId);
    }

    [TestCase(UnmappableTarget.UnknownAccount)]
    [TestCase(UnmappableTarget.RemovedAccount)]
    [TestCase(UnmappableTarget.OtherDevice)]
    [TestCase(UnmappableTarget.UnknownChild)]
    public async Task Handle_ReturnsNotFound_WhenAccountCannotBeMapped(UnmappableTarget target)
    {
        // Arrange
        if (target is UnmappableTarget.RemovedAccount)
            _account.MarkRemoved(DateTimeOffset.UtcNow);
        var command = new MapAccountCommand(
            target is UnmappableTarget.OtherDevice ? Guid.NewGuid() : _account.DeviceId,
            target is UnmappableTarget.UnknownAccount ? Guid.NewGuid() : _account.Id,
            target is UnmappableTarget.UnknownChild ? Guid.NewGuid() : _childId
        );

        // Act
        var result = await _handler.Handle(command, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        _account.ChildId.ShouldBeNull();
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private ValueTask<MapAccountResult> Map(Guid? childId) =>
        _handler.Handle(new MapAccountCommand(_account.DeviceId, _account.Id, childId), Cancellation);

    public enum UnmappableTarget
    {
        UnknownAccount,
        RemovedAccount,
        OtherDevice,
        UnknownChild,
    }
}
