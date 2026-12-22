using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Application.Devices;
using GameOver.Identity.Application.Devices.DeactivateDeviceIdentity;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Domain.Devices;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Identity.UnitTests.Devices;

public sealed class DeactivateDeviceIdentityHandlerTests
{
    private static readonly DateTimeOffset _created = new(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _now = _created.AddDays(3);
    private readonly Guid _deviceId = Guid.NewGuid();
    private InMemoryDeviceIdentities _identities = null!;
    private FakeMachineIdentities _provider = null!;
    private IDeviceIdentityLock _lock = null!;
    private FakeLogger<DeactivateDeviceIdentityHandler> _logger = null!;
    private DeactivateDeviceIdentityHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _identities = new InMemoryDeviceIdentities();
        _provider = new FakeMachineIdentities();
        _lock = Substitute.For<IDeviceIdentityLock>();
        _logger = new FakeLogger<DeactivateDeviceIdentityHandler>();
        _handler = new DeactivateDeviceIdentityHandler(
            _lock,
            _identities.Repository,
            _provider,
            new FakeTimeProvider(_now),
            _logger
        );
    }

    [Test]
    public async Task Handle_DeactivatesMachineUserAndIdentity_WhenIdentityIsActive()
    {
        // Arrange
        var identity = Stored();

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<DeviceIdentityDeactivated>().DeviceId.ShouldBe(_deviceId);
        _provider.Users["subject-1"].IsActive.ShouldBeFalse();
        identity.Status.ShouldBe(DeviceIdentityStatus.Deactivated);
        identity.DeactivatedAt.ShouldBe(_now);
        _logger
            .Collector.GetSnapshot()
            .ShouldHaveSingleItem()
            .Message.ShouldBe($"Deactivating device identity {_deviceId}.");
    }

    [Test]
    public async Task Handle_ReturnsIdentityProviderUnavailable_WhenProviderFails()
    {
        // Arrange
        var identity = Stored();
        _provider.FailBefore = FakeStep.Deactivate;

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<IdentityProviderUnavailableError>();
        identity.IsActive.ShouldBeTrue();
        _provider.Users["subject-1"].IsActive.ShouldBeTrue();
    }

    [Test]
    public async Task Handle_SucceedsWithoutProviderCalls_WhenIdentityIsAlreadyDeactivated()
    {
        // Arrange
        var identity = Stored();
        identity.Deactivate(_created);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<DeviceIdentityDeactivated>();
        _provider.Calls.ShouldBe(0);
        identity.DeactivatedAt.ShouldBe(_created);
    }

    [Test]
    public async Task Handle_DeactivatesUnstoredMachineUser_WhenCreateFailedBeforeStoring()
    {
        // Arrange
        _provider.Users.Add("subject-x", new FakeUser("subject-x", _deviceId));

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<DeviceIdentityDeactivated>();
        _provider.Users["subject-x"].IsActive.ShouldBeFalse();
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenNeitherIdentityNorMachineUserExists()
    {
        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
    }

    [Test]
    public async Task Handle_LocksDeviceBeforeReading_WhenCommandIsHandled()
    {
        // Arrange
        Stored();

        // Act
        await Handle();

        // Assert
        Received.InOrder(() =>
        {
            _lock.Acquire(_deviceId, Arg.Any<CancellationToken>());
            _identities.Repository.GetById(_deviceId, Arg.Any<CancellationToken>());
        });
    }

    private async Task<DeactivateDeviceIdentityResult> Handle() =>
        await _handler.Handle(new DeactivateDeviceIdentityCommand(_deviceId), CancellationToken.None);

    private DeviceIdentity Stored()
    {
        var key = (DevicePublicKey)DevicePublicKey.Parse(TestKeys.Rsa2048).Value!;
        _provider.Users.Add("subject-1", new FakeUser("subject-1", _deviceId));
        var account = new MachineAccount("https://issuer.test", "subject-1", "key-1");
        var identity = DeviceIdentity.Create(_deviceId, Guid.NewGuid(), key, account, _created);
        _identities.Stored.Add(_deviceId, identity);
        return identity;
    }
}
