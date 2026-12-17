using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.GetPairingStatus;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;

namespace GameOver.Devices.UnitTests.Pairing;

public sealed class GetPairingStatusHandlerTests
{
    [Test]
    public async Task Handle_ReturnsExpired_WhenConfirmedIdentityIsNotFound()
    {
        // Arrange
        var clock = TimeProvider.System;
        var deviceId = Guid.NewGuid();
        var pairing = Confirm(clock.GetUtcNow(), deviceId);
        var cancellation = TestContext.CurrentContext.CancellationToken;
        var pairings = Substitute.For<IReadRepository<PairingRequest>>();
        pairings.GetById(pairing.Id, cancellation).Returns(pairing);
        var identities = Substitute.For<IDeviceIdentities>();
        identities.Find(deviceId, cancellation).Returns(new NotFoundError());
        var handler = new GetPairingStatusHandler(pairings, identities, clock);

        // Act
        var result = await handler.Handle(new GetPairingStatusQuery(pairing.Id), cancellation);

        // Assert
        result.Value.ShouldBeOfType<ExpiredPairingStatus>();
    }

    private static PairingRequest Confirm(DateTimeOffset now, Guid deviceId)
    {
        var result = PairingRequest.Start(UserCode.From("BCDFGHJK"), "normalized key", "Windows 11", "1.2.3", now);
        var pairing = result.Value.ShouldBeOfType<PairingRequest>();
        return pairing.Confirm(deviceId, now).Value.ShouldBeOfType<PairingRequest>();
    }
}
