using GameOver.Windows.Application.Sessions;
using Microsoft.Extensions.Logging.Testing;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Sessions;

public class SessionTrackerWatchTests
{
    private FakeWindowsSessions _windows = null!;
    private SessionTracker _tracker = null!;

    [SetUp]
    public void SetUp()
    {
        _windows = new FakeWindowsSessions();
        _tracker = new SessionTracker(_windows, new FakeLogger<SessionTracker>());
    }

    [Test]
    public async Task Watch_YieldsCurrentState_WhenSubscribed()
    {
        // Arrange
        Read(ChildA());
        await using var states = Subscribe();

        // Act
        var first = await Next(states);

        // Assert
        first.ShouldBe(_tracker.Current);
    }

    [Test]
    public async Task Watch_YieldsNewState_WhenSessionsChange()
    {
        // Arrange
        await using var states = Subscribe();
        await Next(states);

        // Act
        Read(ChildA());

        // Assert
        var next = await Next(states);
        next.ShouldHaveSingleItem().UserSid.ShouldBe(SidA);
    }

    [Test]
    public async Task Watch_YieldsNothing_WhenStateIsEqual()
    {
        // Arrange
        Read(ChildA());
        await using var states = Subscribe();
        await Next(states);

        // Act
        Read(ChildA());
        var pending = Next(states);
        var publishedEqualState = pending.IsCompleted;
        Read(ChildB());

        // Assert
        publishedEqualState.ShouldBeFalse();
        var next = await pending;
        next.ShouldHaveSingleItem().UserSid.ShouldBe(SidB);
    }

    [Test]
    public async Task Watch_YieldsOnlyLatestState_WhenSubscriberIsSlow()
    {
        // Arrange
        await using var states = Subscribe();
        await Next(states);

        // Act
        Read(ChildA());
        Read(ChildB());
        Read(ChildA(), ChildB());

        // Assert
        var next = await Next(states);
        next.Count.ShouldBe(2);
    }

    [Test]
    public async Task Watch_ServesEachSubscriber_WhenOneIsSlow()
    {
        // Arrange
        await using var fast = Subscribe();
        await using var slow = Subscribe();
        await Next(fast);
        await Next(slow);

        // Act
        Read(ChildA());
        var first = await Next(fast);
        Read(ChildB());
        var second = await Next(fast);

        // Assert
        first.ShouldHaveSingleItem().UserSid.ShouldBe(SidA);
        second.ShouldHaveSingleItem().UserSid.ShouldBe(SidB);
        var latest = await Next(slow);
        latest.ShouldBe(second);
    }

    [Test]
    public async Task Watch_Ends_WhenCancelled()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        await using var states = _tracker.Watch(cancellation.Token).GetAsyncEnumerator(Token);
        await Next(states);

        // Act
        await cancellation.CancelAsync();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => states.MoveNextAsync().AsTask());
        Should.NotThrow(() => Read(ChildA()));
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private IAsyncEnumerator<IReadOnlyList<UserSession>> Subscribe() => _tracker.Watch(Token).GetAsyncEnumerator(Token);

    private static async Task<IReadOnlyList<UserSession>> Next(IAsyncEnumerator<IReadOnlyList<UserSession>> states)
    {
        var moved = await states.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5), Token);
        moved.ShouldBeTrue();
        return states.Current;
    }

    private void Read(params SessionReading[] sessions)
    {
        _windows.Set(sessions);
        _tracker.Refresh();
    }
}
