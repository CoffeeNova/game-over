namespace GameOver.Windows.Application.Sessions;

public interface ISessionTracker
{
    /// <summary>Sessions with a signed-in user. Empty before the first successful read.</summary>
    IReadOnlyList<UserSession> Current { get; }

    /// <summary>The current state, then later changes. Intermediate states may be skipped.</summary>
    IAsyncEnumerable<IReadOnlyList<UserSession>> Watch(CancellationToken cancellationToken);

    void Refresh();
}
