using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application.Accounts.UnmapRemovedChild;
using GameOver.Devices.Domain.Accounts;
using GameOver.Families.Contracts.Children;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class UnmapRemovedChildHandlerTests
{
    private readonly ChildProfileRemoved _event = new(Guid.NewGuid(), Guid.NewGuid());
    private IRepository<DeviceAccount> _accounts = null!;
    private IUnitOfWork _unitOfWork = null!;
    private UnmapRemovedChildHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _accounts = Substitute.For<IRepository<DeviceAccount>>();
        _unitOfWork = Substitute.For<IUnitOfWork>();
        _handler = new UnmapRemovedChildHandler(_accounts, _unitOfWork, NullLogger<UnmapRemovedChildHandler>.Instance);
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
        Mapped([]);

        // Act
        await _handler.Handle(_event, Cancellation);

        // Assert
        await _unitOfWork.DidNotReceive().SaveChanges(Cancellation);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private void Mapped(IReadOnlyList<DeviceAccount> accounts) =>
        _accounts.List(Arg.Any<ISpecification<DeviceAccount>>(), Cancellation).Returns(accounts);
}
