using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Application.Devices.IdentifyDevice;
using GameOver.Identity.Application.Devices.Models;
using GameOver.Identity.Application.Devices.Specifications;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Devices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Identity.UnitTests.Devices;

public sealed class IdentifyDeviceHandlerTests
{
    private const string Issuer = "https://issuer.test";
    private const string Subject = "subject-1";
    private readonly Guid _deviceId = Guid.NewGuid();
    private readonly Guid _familyId = Guid.NewGuid();
    private IReadRepository<DeviceIdentity> _identities = null!;
    private FakeLogger<IdentifyDeviceHandler> _logger = null!;
    private IdentifyDeviceHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _identities = Substitute.For<IReadRepository<DeviceIdentity>>();
        _logger = new FakeLogger<IdentifyDeviceHandler>();
        _handler = new IdentifyDeviceHandler(_identities, _logger);
    }

    [Test]
    public async Task Handle_ReturnsIdentifiedDevice_WhenActiveAndFamilyMatches()
    {
        // Arrange
        Registered(DeviceIdentityStatus.Active, _familyId);

        // Act
        var result = await Handle(_familyId);

        // Assert
        var device = result.Value.ShouldBeOfType<IdentifiedDevice>();
        device.DeviceId.ShouldBe(_deviceId);
        device.FamilyId.ShouldBe(_familyId);
    }

    [Test]
    public async Task Handle_LogsNothing_WhenDeviceIsIdentified()
    {
        // Arrange
        Registered(DeviceIdentityStatus.Active, _familyId);

        // Act
        await Handle(_familyId);

        // Assert
        _logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenNoRow()
    {
        // Act
        var result = await Handle(_familyId);

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Information);
        record.Message.ShouldBe("Device token refused: unknown subject.");
        record.Message.ShouldNotContain(Subject);
        record.Message.ShouldNotContain(Issuer);
        record.Message.ShouldNotContain(_familyId.ToString());
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenDeactivated()
    {
        // Arrange
        Registered(DeviceIdentityStatus.Deactivated, _familyId);

        // Act
        var result = await Handle(_familyId);

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Information);
        record.Message.ShouldContain(_deviceId.ToString());
        record.Message.ShouldNotContain(_familyId.ToString());
    }

    [Test]
    public async Task Handle_ReturnsFamilyMismatch_WhenFamilyDiffers()
    {
        // Arrange
        var tokenFamilyId = Guid.NewGuid();
        Registered(DeviceIdentityStatus.Active, _familyId);

        // Act
        var result = await Handle(tokenFamilyId);

        // Assert
        result.Value.ShouldBeOfType<FamilyMismatchError>();
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Warning);
        record.Message.ShouldContain(_deviceId.ToString());
        record.Message.ShouldNotContain(_familyId.ToString());
        record.Message.ShouldNotContain(tokenFamilyId.ToString());
    }

    private async Task<IdentifyDeviceResult> Handle(Guid familyId) =>
        await _handler.Handle(
            new IdentifyDeviceQuery(new ProviderAccount(Issuer, Subject), familyId),
            CancellationToken.None
        );

    private void Registered(DeviceIdentityStatus status, Guid familyId) =>
        _identities
            .FirstOrDefault(Arg.Any<DeviceIdentityByProviderAccount>(), Arg.Any<CancellationToken>())
            .Returns(new RegisteredDevice(_deviceId, familyId, status));
}
