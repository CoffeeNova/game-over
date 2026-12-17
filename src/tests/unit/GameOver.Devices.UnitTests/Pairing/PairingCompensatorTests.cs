using GameOver.Devices.Application.Pairing.Compensation;

namespace GameOver.Devices.UnitTests.Pairing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class PairingCompensatorTests
{
    private readonly IPairingCompensationAttempts _attempts = Substitute.For<IPairingCompensationAttempts>();
    private readonly TestPairingRevoker _revoker = new();
    private readonly Guid _pairingId = Guid.NewGuid();
    private readonly Guid _deviceId = Guid.NewGuid();

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task ForRequest_DoesNotRevoke_WhenPairingIsCompleted()
    {
        // Arrange
        _attempts.Abandon(_pairingId, Cancellation).Returns(new PairingAlreadyCompleted());

        // Act
        var result = await Compensator().ForRequest(_pairingId, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationFinished>();
        _revoker.Requested.ShouldBeEmpty();
    }

    [Test]
    public async Task ForRequest_RevokesAndMarks_WhenPairingIsFailed()
    {
        // Arrange
        _attempts.Abandon(_pairingId, Cancellation).Returns(new PairingFailedForCompensation(_deviceId));
        _revoker.Result = new PairingIdentityRevoked();
        _attempts.MarkRevoked(_pairingId, Cancellation).Returns(new PairingRevocationRecorded());

        // Act
        var result = await Compensator().ForRequest(_pairingId, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationFinished>();
        _revoker.Requested.ShouldBe([_deviceId]);
        await _attempts.Received(1).MarkRevoked(_pairingId, Cancellation);
    }

    [Test]
    public async Task ForRequest_DoesNotRevoke_WhenAbandonmentTimesOut()
    {
        // Arrange
        _attempts.Abandon(_pairingId, Cancellation).Returns(new PairingAbandonmentTimedOut());

        // Act
        var result = await Compensator().ForRequest(_pairingId, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationUnavailable>();
        _revoker.Requested.ShouldBeEmpty();
        await _attempts.DidNotReceiveWithAnyArgs().MarkRevoked(default, default);
    }

    [Test]
    public async Task ForRequest_DoesNotRevoke_WhenConflictResolvesToCompleted()
    {
        // Arrange
        _attempts.Abandon(_pairingId, Cancellation).Returns(new PairingAbandonmentConflict());
        _attempts.Read(_pairingId, Cancellation).Returns(new PairingAlreadyCompleted());

        // Act
        var result = await Compensator().ForRequest(_pairingId, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationFinished>();
        await _attempts.Received(1).Abandon(_pairingId, Cancellation);
        await _attempts.Received(1).Read(_pairingId, Cancellation);
        _revoker.Requested.ShouldBeEmpty();
    }

    [Test]
    public async Task ForRequest_DoesNotRevoke_WhenConflictLeavesPairingProvisioning()
    {
        // Arrange
        _attempts.Abandon(_pairingId, Cancellation).Returns(new PairingAbandonmentConflict());
        _attempts.Read(_pairingId, Cancellation).Returns(new PairingStillProvisioning());

        // Act
        var result = await Compensator().ForRequest(_pairingId, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationUnavailable>();
        await _attempts.Received(1).Read(_pairingId, Cancellation);
        _revoker.Requested.ShouldBeEmpty();
    }

    [Test]
    public async Task ForRequest_Revokes_WhenConflictResolvesToFailed()
    {
        // Arrange
        _attempts.Abandon(_pairingId, Cancellation).Returns(new PairingAbandonmentConflict());
        _attempts.Read(_pairingId, Cancellation).Returns(new PairingFailedForCompensation(_deviceId));
        _revoker.Result = new PairingIdentityRevoked();
        _attempts.MarkRevoked(_pairingId, Cancellation).Returns(new PairingRevocationRecorded());

        // Act
        var result = await Compensator().ForRequest(_pairingId, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationFinished>();
        _revoker.Requested.ShouldBe([_deviceId]);
        await _attempts.Received(1).Read(_pairingId, Cancellation);
        await _attempts.Received(1).MarkRevoked(_pairingId, Cancellation);
    }

    [Test]
    public async Task ForRequest_ReturnsUnavailable_WhenRevocationMarkerConflicts()
    {
        // Arrange
        _attempts.Abandon(_pairingId, Cancellation).Returns(new PairingFailedForCompensation(_deviceId));
        _revoker.Result = new PairingIdentityRevoked();
        _attempts.MarkRevoked(_pairingId, Cancellation).Returns(new PairingRevocationRecordingConflict());

        // Act
        var result = await Compensator().ForRequest(_pairingId, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationUnavailable>();
    }

    [Test]
    public async Task ForCleanup_LeavesPairingUnmarked_WhenIdentityIsBusy()
    {
        // Arrange
        _attempts.TryAbandon(_pairingId, Cancellation).Returns(new PairingFailedForCompensation(_deviceId));
        _revoker.Result = new PairingIdentityBusy();

        // Act
        var result = await Compensator().ForCleanup(_pairingId, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationBusy>();
        _revoker.Tried.ShouldBe([_deviceId]);
        await _attempts.DidNotReceiveWithAnyArgs().TryMarkRevoked(default, default);
    }

    [Test]
    public async Task ForCleanup_UsesNonblockingMarker_WhenIdentityIsRevoked()
    {
        // Arrange
        _attempts.TryAbandon(_pairingId, Cancellation).Returns(new PairingFailedForCompensation(_deviceId));
        _revoker.Result = new PairingIdentityRevoked();
        _attempts.TryMarkRevoked(_pairingId, Cancellation).Returns(new PairingRevocationRecorded());

        // Act
        var result = await Compensator().ForCleanup(_pairingId, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationFinished>();
        _revoker.Tried.ShouldBe([_deviceId]);
        await _attempts.Received(1).TryMarkRevoked(_pairingId, Cancellation);
        await _attempts.DidNotReceiveWithAnyArgs().MarkRevoked(default, default);
    }

    [Test]
    public async Task ForCleanup_DoesNotRevoke_WhenAbandonmentIsBusy()
    {
        // Arrange
        _attempts.TryAbandon(_pairingId, Cancellation).Returns(new PairingAbandonmentBusy());

        // Act
        var result = await Compensator().ForCleanup(_pairingId, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationBusy>();
        _revoker.Tried.ShouldBeEmpty();
    }

    private PairingCompensator Compensator() => new(_attempts, _revoker);

    private sealed class TestPairingRevoker : IPairingIdentityRevoker
    {
        public PairingIdentityRevocationResult Result { get; set; }

        public List<Guid> Requested { get; } = [];

        public List<Guid> Tried { get; } = [];

        public ValueTask<PairingIdentityRevocationResult> Revoke(Guid deviceId, CancellationToken cancellationToken)
        {
            Requested.Add(deviceId);
            return ReturnResult();
        }

        public ValueTask<PairingIdentityRevocationResult> TryRevoke(Guid deviceId, CancellationToken cancellationToken)
        {
            Tried.Add(deviceId);
            return ReturnResult();
        }

        private ValueTask<PairingIdentityRevocationResult> ReturnResult()
        {
            if (Result.Value is null)
                throw new InvalidOperationException("The revocation outcome must be configured by the test.");
            return ValueTask.FromResult(Result);
        }
    }
}
