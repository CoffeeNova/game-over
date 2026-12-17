using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Application.Pairing.StartPairing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute.ExceptionExtensions;

namespace GameOver.Devices.UnitTests.Pairing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StartPairingTests
{
    private readonly IStartPairingAttempt _attempt = Substitute.For<IStartPairingAttempt>();
    private static readonly StartPairingCommand _command = new("input", "Windows 11", "1.2.3");
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Run_RetriesWithNewCode_WhenCodeIsTaken()
    {
        // Arrange
        var started = new PairingStartedModel(
            Guid.NewGuid(),
            "LMNP-QRST",
            DateTimeOffset.UnixEpoch,
            TimeSpan.FromSeconds(5)
        );
        StartPairingAttemptResult success = new StartPairingCompleted(started);
        _attempt.Run(_command, Cancellation).Returns(Collision(), success);

        // Act
        var result = await Caller().Run(_command, Cancellation);

        // Assert
        result.Value.ShouldBeSameAs(started);
        await _attempt.Received(2).Run(_command, Cancellation);
    }

    [Test]
    public async Task Run_Throws_WhenCodeIsTakenFourTimes()
    {
        // Arrange
        _attempt.Run(_command, Cancellation).Returns(Collision());
        var pairing = Caller();

        // Act
        var run = () => pairing.Run(_command, Cancellation).AsTask();

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(run);
        await _attempt.Received(4).Run(_command, Cancellation);
    }

    [Test]
    public async Task Run_ReturnsValidationError_WhenCommandRejectsInput()
    {
        // Arrange
        var invalid = new ValidationError(["Invalid key."]);
        StartPairingAttemptResult completed = new StartPairingCompleted(invalid);
        _attempt.Run(_command, Cancellation).Returns(completed);

        // Act
        var result = await Caller().Run(_command, Cancellation);

        // Assert
        result.Value.ShouldBeSameAs(invalid);
        await _attempt.Received(1).Run(_command, Cancellation);
    }

    [Test]
    public async Task Run_PropagatesFailure_WhenAttemptFailsForAnotherReason()
    {
        // Arrange
        var failure = new TimeoutException();
        _attempt.Run(_command, Cancellation).ThrowsAsync(failure);
        var pairing = Caller();

        // Act
        var run = () => pairing.Run(_command, Cancellation).AsTask();

        // Assert
        var actual = await Should.ThrowAsync<TimeoutException>(run);
        actual.ShouldBeSameAs(failure);
        await _attempt.Received(1).Run(_command, Cancellation);
    }

    private static StartPairingAttemptResult Collision() => new PairingCodeConflictError();

    private StartPairing Caller() => new(_attempt, NullLogger<StartPairing>.Instance);
}
