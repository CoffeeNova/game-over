using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.GetPairingStatus;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Devices.UnitTests.Pairing;

public sealed class GetPairingStatusHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _deviceId = Guid.NewGuid();
    private FakeTimeProvider _clock = null!;
    private IDeviceIdentities _identities = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeTimeProvider(_now);
        _identities = Substitute.For<IDeviceIdentities>();
    }

    [Test]
    public async Task Handle_ReturnsPendingWithWindowEnd_WhenClaimed()
    {
        // Arrange
        var pairing = Claimed();
        _clock.Advance(TimeSpan.FromMinutes(9));

        // Act
        var result = await Handle(pairing);

        // Assert
        result.Value.ShouldBeOfType<PendingPairingStatus>().ExpiresAt.ShouldBe(_now + PairingRequest.CompletionWindow);
    }

    [Test]
    public async Task Handle_ReturnsExpired_WhenClaimLapsed()
    {
        // Arrange
        var pairing = Claimed();
        _clock.Advance(PairingRequest.CompletionWindow);

        // Act
        var result = await Handle(pairing);

        // Assert
        result.Value.ShouldBeOfType<ExpiredPairingStatus>();
    }

    [Test]
    public async Task Handle_ReturnsExpired_WhenAbandoned()
    {
        // Arrange
        var pairing = Claimed();
        pairing.Abandon(_now);

        // Act
        var result = await Handle(pairing);

        // Assert
        result.Value.ShouldBeOfType<ExpiredPairingStatus>();
    }

    [Test]
    public async Task Handle_ReturnsPaired_WhenCompletedAndIdentityActive()
    {
        // Arrange
        var pairing = Claimed();
        pairing.Complete(_now);
        _identities.Find(_deviceId, Cancellation).Returns(Identity());

        // Act
        var result = await Handle(pairing);

        // Assert
        result.Value.ShouldBeOfType<PairedPairingStatus>();
    }

    [Test]
    public async Task Handle_ReturnsExpired_WhenCompletedIdentityIsNotFound()
    {
        // Arrange
        var pairing = Claimed();
        pairing.Complete(_now);
        _identities.Find(_deviceId, Cancellation).Returns(new NotFoundError());

        // Act
        var result = await Handle(pairing);

        // Assert
        result.Value.ShouldBeOfType<ExpiredPairingStatus>();
    }

    [Test]
    public async Task Handle_CallsNoIdentity_WhenClaimed()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        await Handle(pairing);

        // Assert
        await _identities.DidNotReceiveWithAnyArgs().Find(default, default);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private async Task<GetPairingStatusResult> Handle(PairingRequest pairing)
    {
        var pairings = Substitute.For<IReadRepository<PairingRequest>>();
        pairings.GetById(pairing.Id, Cancellation).Returns(pairing);
        var handler = new GetPairingStatusHandler(pairings, _identities, _clock);
        return await handler.Handle(new GetPairingStatusQuery(pairing.Id), Cancellation);
    }

    private PairingRequest Claimed()
    {
        var result = PairingRequest.Start(UserCode.From("BCDFGHJK"), "normalized key", "Windows 11", "1.2.3", _now);
        var pairing = result.Value.ShouldBeOfType<PairingRequest>();
        pairing.Claim(_deviceId, Guid.NewGuid(), "PC", Guid.NewGuid(), _now).Value.ShouldBeOfType<PairingRequest>();
        return pairing;
    }

    private DeviceIdentityModel Identity() =>
        new(_deviceId, "subject", "key", new Uri("https://issuer.test/token"), "https://issuer.test", ["openid"]);
}
