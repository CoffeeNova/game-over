using Microsoft.Extensions.Time.Testing;

namespace GameOver.IdentityProvider.E2ETests.Login;

public sealed class PasswordPacerTests
{
    [Test]
    public async Task WaitTurn_CompletesImmediately_WhenNoStepWasRecorded()
    {
        // Arrange
        var pacer = new PasswordPacer(new FakeTimeProvider());

        // Act
        var turn = pacer.WaitTurn(CancellationToken.None);

        // Assert
        turn.IsCompleted.ShouldBeTrue();
        await turn;
    }

    [Test]
    public async Task WaitTurn_WaitsForRemainingInterval_WhenLastStepWasRecently()
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var pacer = new PasswordPacer(clock);
        pacer.Record();
        clock.Advance(TimeSpan.FromSeconds(4));

        // Act
        var turn = pacer.WaitTurn(CancellationToken.None);

        // Assert
        turn.IsCompleted.ShouldBeFalse();
        clock.Advance(TimeSpan.FromSeconds(7));
        await turn;
    }

    [Test]
    public async Task WaitTurn_CompletesImmediately_WhenIntervalHasPassed()
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var pacer = new PasswordPacer(clock);
        pacer.Record();
        clock.Advance(TimeSpan.FromSeconds(11));

        // Act
        var turn = pacer.WaitTurn(CancellationToken.None);

        // Assert
        turn.IsCompleted.ShouldBeTrue();
        await turn;
    }

    [Test]
    public async Task Record_PostponesNextTurn_WhenCalledAfterWaitTurn()
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var pacer = new PasswordPacer(clock);
        await pacer.WaitTurn(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(10));
        pacer.Record();

        // Act
        var turn = pacer.WaitTurn(CancellationToken.None);

        // Assert
        clock.Advance(TimeSpan.FromSeconds(1));
        turn.IsCompleted.ShouldBeFalse();
        clock.Advance(TimeSpan.FromSeconds(10));
        await turn;
    }
}
