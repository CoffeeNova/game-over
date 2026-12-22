using GameOver.Windows.Application.Sessions;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Sessions;

public class SessionTrackerWatchTests
{
    private TrackerFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new TrackerFixture();

    [Test]
    public async Task Watch_YieldsCurrentState_WhenSubscribed()
    {
        // Arrange
        _fixture.Read(ChildA());
        await using var states = Subscribe();

        // Act
        var first = await Next(states);

        // Assert
        first.ShouldBe(_fixture.Tracker.Current);
    }

    [Test]
    public async Task Watch_YieldsNewState_WhenSessionsChange()
    {
        // Arrange
        await using var states = Subscribe();
        await Next(states);

        // Act
        _fixture.Read(ChildA());

        // Assert
        var next = await Next(states);
        next.ShouldHaveSingleItem().UserSid.ShouldBe(SidA);
    }

    [Test]
    public async Task Watch_YieldsNothing_WhenStateIsEqual()
    {
        // Arrange
        _fixture.Read(ChildA());
        await using var states = Subscribe();
        await Next(states);

        // Act
        _fixture.Read(ChildA());
        var pending = Next(states);
        var publishedEqualState = pending.IsCompleted;
        _fixture.Read(ChildB());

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
        _fixture.Read(ChildA());
        _fixture.Read(ChildB());
        _fixture.Read(ChildA(), ChildB());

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
        _fixture.Read(ChildA());
        var first = await Next(fast);
        _fixture.Read(ChildB());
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
        await using var states = _fixture.Tracker.Watch(cancellation.Token).GetAsyncEnumerator(Token);
        await Next(states);

        // Act
        await cancellation.CancelAsync();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => states.MoveNextAsync().AsTask());
        Should.NotThrow(() => _fixture.Read(ChildA()));
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private IAsyncEnumerator<IReadOnlyList<UserSession>> Subscribe() =>
        _fixture.Tracker.Watch(Token).GetAsyncEnumerator(Token);

    private static async Task<IReadOnlyList<UserSession>> Next(IAsyncEnumerator<IReadOnlyList<UserSession>> states)
    {
        var moved = await states.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5), Token);
        moved.ShouldBeTrue();
        return states.Current;
    }
}
