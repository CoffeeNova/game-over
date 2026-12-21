using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.UnitTests.Pairing;

public sealed class PairingAccessTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _familyId = Guid.NewGuid();
    private readonly Guid _parentId = Guid.NewGuid();

    [Test]
    public void AccessFor_ReturnsClaimable_WhenPending()
    {
        // Arrange
        var pairing = StartPairing();

        // Act
        var access = pairing.AccessFor(_parentId, _familyId, _now);

        // Assert
        access.ShouldBeOfType<PairingAccess.Claimable>();
    }

    [Test]
    public void AccessFor_ReturnsResumable_WhenClaimedBySameParentAndFamily()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var access = pairing.AccessFor(_parentId, _familyId, _now.AddMinutes(1));

        // Assert
        access.ShouldBeOfType<PairingAccess.Resumable>();
    }

    [Test]
    public void AccessFor_ReturnsUnavailable_WhenClaimedByOtherParent()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var access = pairing.AccessFor(Guid.NewGuid(), _familyId, _now);

        // Assert
        access.ShouldBeOfType<PairingAccess.Unavailable>();
    }

    [Test]
    public void AccessFor_ReturnsUnavailable_WhenClaimedForOtherFamily()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var access = pairing.AccessFor(_parentId, Guid.NewGuid(), _now);

        // Assert
        access.ShouldBeOfType<PairingAccess.Unavailable>();
    }

    [Test]
    public void AccessFor_ReturnsCompletedByCaller_WhenCompletedBySameParentAndFamily()
    {
        // Arrange
        var pairing = Claimed();
        pairing.Complete(_now);

        // Act
        var access = pairing.AccessFor(_parentId, _familyId, _now);

        // Assert
        access.ShouldBeOfType<PairingAccess.CompletedByCaller>();
    }

    [Test]
    public void AccessFor_ReturnsUnavailable_WhenCompletedByOtherParent()
    {
        // Arrange
        var pairing = Claimed();
        pairing.Complete(_now);

        // Act
        var access = pairing.AccessFor(Guid.NewGuid(), _familyId, _now);

        // Assert
        access.ShouldBeOfType<PairingAccess.Unavailable>();
    }

    [Test]
    public void AccessFor_ReturnsLapsedByCaller_WhenOwnClaimLapsed()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var access = pairing.AccessFor(_parentId, _familyId, _now.AddMinutes(10));

        // Assert
        access.ShouldBeOfType<PairingAccess.LapsedByCaller>();
    }

    [Test]
    public void AccessFor_ReturnsLapsedByCaller_WhenOwnClaimHasNoAttemptsLeft()
    {
        // Arrange
        var pairing = Claimed();
        for (var attempt = 0; attempt < PairingRequest.MaxCompletionAttempts; attempt++)
            pairing.RecordAttempt(_now);

        // Act
        var access = pairing.AccessFor(_parentId, _familyId, _now.AddMinutes(1));

        // Assert
        access.ShouldBeOfType<PairingAccess.LapsedByCaller>();
    }

    [Test]
    public void AccessFor_ReturnsUnavailable_WhenOtherParentsClaimLapsed()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var access = pairing.AccessFor(Guid.NewGuid(), _familyId, _now.AddMinutes(10));

        // Assert
        access.ShouldBeOfType<PairingAccess.Unavailable>();
    }

    [Test]
    public void AccessFor_ReturnsUnavailable_WhenExpired()
    {
        // Arrange
        var pairing = StartPairing();

        // Act
        var access = pairing.AccessFor(_parentId, _familyId, _now.AddMinutes(10));

        // Assert
        access.ShouldBeOfType<PairingAccess.Unavailable>();
    }

    [Test]
    public void AccessFor_ReturnsUnavailable_WhenAbandoned()
    {
        // Arrange
        var pairing = Claimed();
        pairing.Abandon(_now);

        // Act
        var access = pairing.AccessFor(_parentId, _familyId, _now);

        // Assert
        access.ShouldBeOfType<PairingAccess.Unavailable>();
    }

    private PairingRequest Claimed()
    {
        var pairing = StartPairing();
        pairing.Claim(Guid.CreateVersion7(), _familyId, "PC", _parentId, _now).Value.ShouldBeOfType<PairingRequest>();
        return pairing;
    }

    private static PairingRequest StartPairing() =>
        PairingRequest
            .Start(UserCode.From("BCDFGHJK"), "normalized key", "Windows 11", "1.2.3", _now)
            .Value.ShouldBeOfType<PairingRequest>();
}
