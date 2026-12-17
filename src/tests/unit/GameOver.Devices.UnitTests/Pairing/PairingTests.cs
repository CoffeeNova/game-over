using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Pairing;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.UnitTests.Pairing;

[TestFixture]
public sealed class PairingTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private const string NormalizedPublicKey = "normalized public key from Identity";
    private const string OsVersion = "Windows 11 (24H2)";
    private const string ClientVersion = "1.2.3-beta_1+build";

    [Test]
    public void Start_SetsExpiry_WhenInputIsValid()
    {
        // Arrange
        var code = UserCode.From("BCDFGHJK");

        // Act
        var result = PairingAggregate.Start(code, NormalizedPublicKey, OsVersion, ClientVersion, _now);

        // Assert
        var pairing = result.Value.ShouldBeOfType<PairingAggregate>();
        pairing.StartedAt.ShouldBe(_now);
        pairing.ExpiresAt.ShouldBe(_now.AddMinutes(10));
        PairingAggregate.PollInterval.ShouldBe(TimeSpan.FromSeconds(5));
    }

    [Test]
    public void Start_PreservesInputs_WhenVersionsHaveMaximumLength()
    {
        // Arrange
        var code = UserCode.From("BCDFGHJK");
        var osVersion = new string('A', 99) + " ";
        var clientVersion = new string('1', 49) + "+";

        // Act
        var result = PairingAggregate.Start(code, NormalizedPublicKey, osVersion, clientVersion, _now);

        // Assert
        var pairing = result.Value.ShouldBeOfType<PairingAggregate>();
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
        var result = PairingAggregate.Start(code, NormalizedPublicKey, osVersion!, clientVersion!, _now);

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
        var result = PairingAggregate.Start(code, NormalizedPublicKey, osVersion, clientVersion, _now);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Start_ReturnsValidationError_WhenUserCodeIsDefault()
    {
        // Act
        var result = PairingAggregate.Start(default, NormalizedPublicKey, OsVersion, ClientVersion, _now);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Start_StoresUtcTimestamps_WhenNowHasAnOffset()
    {
        // Arrange
        var code = UserCode.From("BCDFGHJK");
        var now = _now.ToOffset(TimeSpan.FromHours(2));

        // Act
        var result = PairingAggregate.Start(code, NormalizedPublicKey, OsVersion, ClientVersion, now);

        // Assert
        var pairing = result.Value.ShouldBeOfType<PairingAggregate>();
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
    public void Confirm_ReturnsPairing_WhenPending()
    {
        // Arrange
        var pairing = StartPairing();
        var deviceId = Guid.CreateVersion7();
        var confirmedAt = _now.AddMinutes(10).AddTicks(-1);

        // Act
        var result = pairing.Confirm(deviceId, confirmedAt.ToOffset(TimeSpan.FromHours(2)));

        // Assert
        result.Value.ShouldBeSameAs(pairing);
        pairing.DeviceId.ShouldBe(deviceId);
        (pairing.ConfirmedAt?.EqualsExact(confirmedAt)).ShouldBe(true);
        pairing.StateAt(confirmedAt).ShouldBe(PairingState.Confirmed);
    }

    [Test]
    public void StateAt_ReturnsConfirmed_WhenConfirmedAndPastExpiry()
    {
        // Arrange
        var pairing = StartPairing();
        pairing.Confirm(Guid.CreateVersion7(), _now).Value.ShouldBeOfType<PairingAggregate>();

        // Act
        var state = pairing.StateAt(_now.AddMinutes(11));

        // Assert
        state.ShouldBe(PairingState.Confirmed);
    }

    [Test]
    public void Confirm_ReturnsPairingUnavailable_WhenAlreadyConfirmed()
    {
        // Arrange
        var pairing = StartPairing();
        var deviceId = Guid.CreateVersion7();
        pairing.Confirm(deviceId, _now).Value.ShouldBeOfType<PairingAggregate>();

        // Act
        var result = pairing.Confirm(Guid.CreateVersion7(), _now.AddMinutes(1));

        // Assert
        result.Value.ShouldBeOfType<PairingUnavailableError>();
        pairing.DeviceId.ShouldBe(deviceId);
        pairing.ConfirmedAt.ShouldBe(_now);
    }

    [TestCase(10)]
    [TestCase(11)]
    public void Confirm_ReturnsPairingUnavailable_WhenExpired(int elapsedMinutes)
    {
        // Arrange
        var pairing = StartPairing();

        // Act
        var result = pairing.Confirm(Guid.CreateVersion7(), _now.AddMinutes(elapsedMinutes));

        // Assert
        result.Value.ShouldBeOfType<PairingUnavailableError>();
        pairing.DeviceId.ShouldBeNull();
        pairing.ConfirmedAt.ShouldBeNull();
    }

    private static PairingAggregate StartPairing() =>
        PairingAggregate
            .Start(UserCode.From("BCDFGHJK"), NormalizedPublicKey, OsVersion, ClientVersion, _now)
            .Value.ShouldBeOfType<PairingAggregate>();
}
