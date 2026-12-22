using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application.Accounts;
using GameOver.Devices.Application.Accounts.UnmapRemovedChild;
using GameOver.Devices.Domain.Accounts;
using GameOver.Families.Contracts.Children;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class UnmapRemovedChildHandlerTests
{
    private readonly ChildProfileRemoved _event = new(Guid.NewGuid(), Guid.NewGuid());
    private IReadRepository<DeviceAccount> _reader = null!;
    private IRepository<DeviceAccount> _accounts = null!;
    private IDeviceAccountsLock _lock = null!;
    private IUnitOfWork _unitOfWork = null!;
    private UnmapRemovedChildHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _reader = Substitute.For<IReadRepository<DeviceAccount>>();
        _accounts = Substitute.For<IRepository<DeviceAccount>>();
        _lock = Substitute.For<IDeviceAccountsLock>();
        _unitOfWork = Substitute.For<IUnitOfWork>();
        var logger = NullLogger<UnmapRemovedChildHandler>.Instance;
        _handler = new UnmapRemovedChildHandler(_reader, _accounts, _lock, _unitOfWork, logger);
    }

    [Test]
    public async Task Handle_UnmapsAndSaves_WhenChildHasAccounts()
    {
        // Arrange
        var account = DeviceAccount.Create(
            _event.FamilyId,
            Guid.NewGuid(),
            new AccountReport("S-1-5-21-1-2-3-1001", "Masha", false)
        );
        account.MapTo(_event.ChildId);
        Mapped([account]);
        OnDevices([account.DeviceId]);

        // Act
        await _handler.Handle(_event, Cancellation);

        // Assert
        account.ChildId.ShouldBeNull();
        await _unitOfWork.Received(1).SaveChanges(Cancellation);
    }

    [Test]
    public async Task Handle_DoesNotSave_WhenChildHasNoAccounts()
    {
        // Arrange
        OnDevices([]);

        // Act
        await _handler.Handle(_event, Cancellation);

        // Assert
        await _unitOfWork.DidNotReceive().SaveChanges(Cancellation);
    }

    [Test]
    public async Task Handle_LocksEveryDeviceOnceInOrderBeforeReadingAccounts_WhenChildHasAccounts()
    {
        // Arrange
        var first = new Guid("00000000-0000-0000-0000-000000000001");
        var second = new Guid("00000000-0000-0000-0000-000000000002");
        Mapped([]);
        OnDevices([second, first, second]);

        // Act
        await _handler.Handle(_event, Cancellation);

        // Assert
        Received.InOrder(() =>
        {
            _lock.Acquire(first, Cancellation);
            _lock.Acquire(second, Cancellation);
            _accounts.List(Arg.Any<ISpecification<DeviceAccount>>(), Cancellation);
        });
        await _lock.Received(2).Acquire(Arg.Any<Guid>(), Cancellation);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private void Mapped(IReadOnlyList<DeviceAccount> accounts) =>
        _accounts.List(Arg.Any<ISpecification<DeviceAccount>>(), Cancellation).Returns(accounts);

    private void OnDevices(IReadOnlyList<Guid> deviceIds) =>
        _reader.List(Arg.Any<ISpecification<DeviceAccount, Guid>>(), Cancellation).Returns(deviceIds);
}
