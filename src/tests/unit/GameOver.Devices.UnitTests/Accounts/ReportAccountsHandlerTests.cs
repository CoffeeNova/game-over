using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Accounts;
using GameOver.Devices.Application.Accounts.ReportAccounts;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class ReportAccountsHandlerTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";

    private static readonly DateTimeOffset _now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private readonly Device _device = Device
        .Create(Guid.NewGuid(), Guid.NewGuid(), "PC", DevicePlatform.Windows, "Windows 11", "1.0")
        .Value.ShouldBeOfType<Device>();
    private IReadRepository<Device> _devices = null!;
    private IRepository<DeviceAccount> _accounts = null!;
    private IDeviceAccountsLock _lock = null!;
    private ReportAccountsHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _devices = Substitute.For<IReadRepository<Device>>();
        _accounts = Substitute.For<IRepository<DeviceAccount>>();
        _lock = Substitute.For<IDeviceAccountsLock>();
        var caller = Substitute.For<ICallerContext>();
        caller.Caller.Returns(new DeviceCaller(_device.Id));
        _handler = new ReportAccountsHandler(
            _devices,
            _accounts,
            _lock,
            caller,
            new FakeTimeProvider(_now),
            NullLogger<ReportAccountsHandler>.Instance
        );
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenDeviceRowIsMissing()
    {
        // Arrange
        Stored([]);

        // Act
        var result = await Report(Account(Sid));

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        _accounts.DidNotReceive().Add(Arg.Any<DeviceAccount>());
    }

    [Test]
    public async Task Handle_AddsNewAccounts_WhenListIsValid()
    {
        // Arrange
        DeviceExists();
        Stored([DeviceAccount.Create(_device.FamilyId, _device.Id, Account(Sid))]);

        // Act
        var result = await Report(Account("S-1-5-21-1-2-3-1002"), Account("S-1-5-21-1-2-3-1003"));

        // Assert
        result.Value.ShouldBeOfType<AccountsReported>().ShouldBe(new AccountsReported(2, 2, 1, 0));
        _accounts.Received(2).Add(Arg.Any<DeviceAccount>());
    }

    [Test]
    public async Task Handle_LocksDeviceBeforeReading_WhenDeviceExists()
    {
        // Arrange
        DeviceExists();
        Stored([]);

        // Act
        await Report(Account(Sid));

        // Assert
        Received.InOrder(() =>
        {
            _lock.Acquire(_device.Id, Cancellation);
            _accounts.List(Arg.Any<ISpecification<DeviceAccount>>(), Cancellation);
        });
    }

    [Test]
    public async Task Handle_DeletesEvictedAccounts_WhenCapIsExceeded()
    {
        // Arrange
        DeviceExists();
        DeviceAccount[] stored = [.. Enumerable.Range(0, 200).Select(Removed)];
        Stored(stored);

        // Act
        var result = await Report(Account(Sid));

        // Assert
        result.Value.ShouldBeOfType<AccountsReported>().Evicted.ShouldBe(1);
        _accounts.Received(1).Remove(Arg.Any<DeviceAccount>());
    }

    [Test]
    public async Task Handle_ReturnsValidationError_WhenListIsInvalid()
    {
        // Arrange
        DeviceExists();
        Stored([]);

        // Act
        var result = await Report(Account("S-1-5-18"));

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
        _accounts.DidNotReceive().Add(Arg.Any<DeviceAccount>());
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static AccountReport Account(string sid) => new(sid, "Masha", false);

    private DeviceAccount Removed(int index)
    {
        var account = DeviceAccount.Create(_device.FamilyId, _device.Id, Account($"S-1-5-21-9-9-9-{index}"));
        account.MarkRemoved(_now.AddDays(-1));
        return account;
    }

    private void DeviceExists() => _devices.GetById(_device.Id, Cancellation).Returns(_device);

    private void Stored(IReadOnlyList<DeviceAccount> accounts) =>
        _accounts.List(Arg.Any<ISpecification<DeviceAccount>>(), Cancellation).Returns(accounts);

    private ValueTask<ReportAccountsResult> Report(params AccountReport[] accounts) =>
        _handler.Handle(new ReportAccountsCommand(accounts), Cancellation);
}
