using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.UnitTests.Pairing;

[TestFixture]
public sealed class PairingRequestTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _deviceId = Guid.CreateVersion7();
    private readonly Guid _familyId = Guid.NewGuid();
    private readonly Guid _parentId = Guid.NewGuid();

    private const string NormalizedPublicKey = "normalized public key from Identity";
    private const string OsVersion = "Windows 11 (24H2)";
    private const string ClientVersion = "1.2.3-beta_1+build";

    [Test]
    public void Start_SetsExpiry_WhenInputIsValid()
    {
        // Arrange
        var code = UserCode.From("BCDFGHJK");

        // Act
        var result = PairingRequest.Start(code, NormalizedPublicKey, OsVersion, ClientVersion, _now);

        // Assert
        var pairing = result.Value.ShouldBeOfType<PairingRequest>();
        pairing.StartedAt.ShouldBe(_now);
        pairing.ExpiresAt.ShouldBe(_now.AddMinutes(10));
        PairingRequest.PollInterval.ShouldBe(TimeSpan.FromSeconds(5));
    }

    [Test]
    public void Start_PreservesInputs_WhenVersionsHaveMaximumLength()
    {
        // Arrange
        var code = UserCode.From("BCDFGHJK");
        var osVersion = new string('A', 99) + " ";
        var clientVersion = new string('1', 49) + "+";

        // Act
        var result = PairingRequest.Start(code, NormalizedPublicKey, osVersion, clientVersion, _now);

        // Assert
        var pairing = result.Value.ShouldBeOfType<PairingRequest>();
        pairing.UserCode.ShouldBe("BCDFGHJK");
        pairing.PublicKey.ShouldBe(NormalizedPublicKey);
        pairing.OsVersion.ShouldBe(osVersion);
        pairing.ClientVersion.ShouldBe(clientVersion);
    }

    [TestCase(null, ClientVersion)]
    [TestCase("", ClientVersion)]
    [TestCase(" ", ClientVersion)]
    [TestCase("Windows \u0410", ClientVersion)]
    [TestCase("Windows\u202e11", ClientVersion)]
    [TestCase("Win\u0007dows", ClientVersion)]
    [TestCase("Windows\n", ClientVersion)]
    [TestCase(OsVersion, null)]
    [TestCase(OsVersion, "")]
    [TestCase(OsVersion, " ")]
    [TestCase(OsVersion, "1.0-\u0410")]
    [TestCase(OsVersion, "1.0\u202e")]
    [TestCase(OsVersion, "1.0\u0007")]
    [TestCase(OsVersion, "1.0\n")]
    public void Start_ReturnsValidationError_WhenClientTextIsInvalid(string? osVersion, string? clientVersion)
    {
        // Arrange
        var code = UserCode.From("BCDFGHJK");

        // Act
        var result = PairingRequest.Start(code, NormalizedPublicKey, osVersion!, clientVersion!, _now);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [TestCase(101, 50)]
    [TestCase(100, 51)]
    public void Start_ReturnsValidationError_WhenClientTextIsTooLong(int osLength, int clientLength)
    {
        // Arrange
        var code = UserCode.From("BCDFGHJK");
        var osVersion = new string('A', osLength);
        var clientVersion = new string('1', clientLength);

        // Act
        var result = PairingRequest.Start(code, NormalizedPublicKey, osVersion, clientVersion, _now);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Start_ThrowsArgumentNullException_WhenUserCodeIsNull()
    {
        // Act / Assert
        Should.Throw<ArgumentNullException>(() =>
            PairingRequest.Start(null!, NormalizedPublicKey, OsVersion, ClientVersion, _now)
        );
    }

    [Test]
    public void Start_StoresUtcTimestamps_WhenNowHasAnOffset()
    {
        // Arrange
        var code = UserCode.From("BCDFGHJK");
        var now = _now.ToOffset(TimeSpan.FromHours(2));

        // Act
        var result = PairingRequest.Start(code, NormalizedPublicKey, OsVersion, ClientVersion, now);

        // Assert
        var pairing = result.Value.ShouldBeOfType<PairingRequest>();
        pairing.StartedAt.EqualsExact(_now).ShouldBeTrue();
        pairing.ExpiresAt.EqualsExact(_now.AddMinutes(10)).ShouldBeTrue();
    }

    [Test]
    public void StateAt_ReturnsPending_WhenBeforeExpiry()
    {
        // Arrange
        var pairing = StartPairing();

        // Act
        var state = pairing.StateAt(_now.AddMinutes(10).AddTicks(-1));

        // Assert
        state.ShouldBe(PairingState.Pending);
    }

    [Test]
    public void StateAt_ReturnsExpired_WhenAtExpiry()
    {
        // Arrange
        var pairing = StartPairing();

        // Act
        var state = pairing.StateAt(_now.AddMinutes(10));

        // Assert
        state.ShouldBe(PairingState.Expired);
    }

    [Test]
    public void StateAt_ReturnsExpired_WhenAfterExpiry()
    {
        // Arrange
        var pairing = StartPairing();

        // Act
        var state = pairing.StateAt(_now.AddMinutes(10).AddTicks(1));

        // Assert
        state.ShouldBe(PairingState.Expired);
    }

    [Test]
    public void Claim_StoresClaimData_WhenPending()
    {
        // Arrange
        var pairing = StartPairing();
        var claimedAt = _now.AddMinutes(10).AddTicks(-1);

        // Act
        var result = pairing.Claim(
            _deviceId,
            _familyId,
            "  Misha's PC ",
            _parentId,
            claimedAt.ToOffset(TimeSpan.FromHours(2))
        );

        // Assert
        result.Value.ShouldBeSameAs(pairing);
        pairing.DeviceId.ShouldBe(_deviceId);
        pairing.FamilyId.ShouldBe(_familyId);
        pairing.ClaimedBy.ShouldBe(_parentId);
        pairing.DeviceName.ShouldBe("Misha's PC");
        (pairing.ConfirmedAt?.EqualsExact(claimedAt)).ShouldBe(true);
        pairing.StateAt(claimedAt).ShouldBe(PairingState.Claimed);
    }

    [Test]
    public void Claim_ReturnsUnavailable_WhenAlreadyClaimed()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var result = pairing.Claim(Guid.CreateVersion7(), _familyId, "Other", _parentId, _now.AddMinutes(1));

        // Assert
        result.Value.ShouldBeOfType<PairingUnavailableError>();
        pairing.DeviceId.ShouldBe(_deviceId);
        pairing.ConfirmedAt.ShouldBe(_now);
    }

    [TestCase(10)]
    [TestCase(11)]
    public void Claim_ReturnsUnavailable_WhenExpired(int elapsedMinutes)
    {
        // Arrange
        var pairing = StartPairing();

        // Act
        var result = pairing.Claim(_deviceId, _familyId, "PC", _parentId, _now.AddMinutes(elapsedMinutes));

        // Assert
        result.Value.ShouldBeOfType<PairingUnavailableError>();
        pairing.DeviceId.ShouldBeNull();
        pairing.ConfirmedAt.ShouldBeNull();
    }

    [Test]
    public void StateAt_ReturnsClaimed_WhenClaimedWithinWindow()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var state = pairing.StateAt(_now.AddMinutes(10).AddTicks(-1));

        // Assert
        state.ShouldBe(PairingState.Claimed);
    }

    [Test]
    public void StateAt_ReturnsClaimLapsed_WhenWindowPassed()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var state = pairing.StateAt(_now.AddMinutes(10));

        // Assert
        state.ShouldBe(PairingState.ClaimLapsed);
    }

    [Test]
    public void StateAt_ReturnsClaimed_WhenCodeExpiredButWindowOpen()
    {
        // Arrange
        var pairing = StartPairing();
        pairing.Claim(_deviceId, _familyId, "PC", _parentId, _now.AddMinutes(9));

        // Act
        var state = pairing.StateAt(_now.AddMinutes(15));

        // Assert
        state.ShouldBe(PairingState.Claimed);
    }

    [Test]
    public void StateAt_ReturnsClaimed_WhenThirdAttemptRecorded()
    {
        // Arrange
        var pairing = Claimed();
        for (var attempt = 0; attempt < PairingRequest.MaxCompletionAttempts; attempt++)
            pairing.RecordAttempt(_now).Value.ShouldBeOfType<PairingRequest>();

        // Act
        var state = pairing.StateAt(_now.AddMinutes(1));

        // Assert
        state.ShouldBe(PairingState.Claimed);
        pairing.RemainingAttempts.ShouldBe(0);
    }

    [Test]
    public void RecordAttempt_ReturnsUnavailable_WhenAttemptsUsedUp()
    {
        // Arrange
        var pairing = Claimed();
        for (var attempt = 0; attempt < PairingRequest.MaxCompletionAttempts; attempt++)
            pairing.RecordAttempt(_now);

        // Act
        var result = pairing.RecordAttempt(_now);

        // Assert
        result.Value.ShouldBeOfType<PairingUnavailableError>();
        pairing.CompletionAttempts.ShouldBe(3);
    }

    [Test]
    public void RecordAttempt_ReturnsUnavailable_WhenClaimLapsed()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var result = pairing.RecordAttempt(_now.AddMinutes(10));

        // Assert
        result.Value.ShouldBeOfType<PairingUnavailableError>();
    }

    [Test]
    public void Complete_Succeeds_WhenThirdAttemptRecorded()
    {
        // Arrange
        var pairing = Claimed();
        for (var attempt = 0; attempt < PairingRequest.MaxCompletionAttempts; attempt++)
            pairing.RecordAttempt(_now);

        // Act
        var result = pairing.Complete(_now.AddMinutes(1));

        // Assert
        result.Value.ShouldBeSameAs(pairing);
        pairing.StateAt(_now.AddMinutes(1)).ShouldBe(PairingState.Completed);
    }

    [Test]
    public void Complete_ClearsDeviceName_WhenClaimed()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        pairing.Complete(_now);

        // Assert
        pairing.DeviceName.ShouldBeNull();
        pairing.CompletedAt.ShouldBe(_now);
    }

    [Test]
    public void Abandon_ClearsDeviceName_WhenClaimed()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        pairing.Abandon(_now);

        // Assert
        pairing.DeviceName.ShouldBeNull();
        pairing.StateAt(_now).ShouldBe(PairingState.Abandoned);
    }

    [Test]
    public void Abandon_Succeeds_WhenClaimLapsed()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var result = pairing.Abandon(_now.AddMinutes(10));

        // Assert
        result.Value.ShouldBeSameAs(pairing);
    }

    [Test]
    public void Complete_ReturnsUnavailable_WhenAbandoned()
    {
        // Arrange
        var pairing = Claimed();
        pairing.Abandon(_now);

        // Act
        var result = pairing.Complete(_now);

        // Assert
        result.Value.ShouldBeOfType<PairingUnavailableError>();
    }

    [Test]
    public void Abandon_ReturnsUnavailable_WhenCompleted()
    {
        // Arrange
        var pairing = Claimed();
        pairing.Complete(_now);

        // Act
        var result = pairing.Abandon(_now);

        // Assert
        result.Value.ShouldBeOfType<PairingUnavailableError>();
    }

    [Test]
    public void ReleaseIdentity_ReturnsUnavailable_WhenNotAbandoned()
    {
        // Arrange
        var pairing = Claimed();

        // Act
        var result = pairing.ReleaseIdentity(_now);

        // Assert
        result.Value.ShouldBeOfType<PairingUnavailableError>();
    }

    [Test]
    public void ReleaseIdentity_ReturnsUnavailable_WhenAlreadyReleased()
    {
        // Arrange
        var pairing = Claimed();
        pairing.Abandon(_now);
        pairing.ReleaseIdentity(_now).Value.ShouldBeOfType<PairingRequest>();

        // Act
        var result = pairing.ReleaseIdentity(_now.AddMinutes(1));

        // Assert
        result.Value.ShouldBeOfType<PairingUnavailableError>();
        pairing.IdentityReleasedAt.ShouldBe(_now);
    }

    private PairingRequest Claimed()
    {
        var pairing = StartPairing();
        pairing.Claim(_deviceId, _familyId, "PC", _parentId, _now).Value.ShouldBeOfType<PairingRequest>();
        return pairing;
    }

    private static PairingRequest StartPairing() =>
        PairingRequest
            .Start(UserCode.From("BCDFGHJK"), NormalizedPublicKey, OsVersion, ClientVersion, _now)
            .Value.ShouldBeOfType<PairingRequest>();
}
