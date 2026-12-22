using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Application.Sessions;

internal sealed class SessionTracker : ISessionTracker
{
    private readonly IWindowsSessions _sessions;
    private readonly ILogger<SessionTracker> _logger;
    private readonly Lock _gate = new();
    private readonly List<Channel<IReadOnlyList<UserSession>>> _subscribers = [];
    private IReadOnlyList<UserSession> _current = [];
    private bool _readFailing;
    private int? _unknownLockSessionId;

    public SessionTracker(IWindowsSessions sessions, ILogger<SessionTracker> logger)
    {
        _sessions = sessions;
        _logger = logger;
    }

    public IReadOnlyList<UserSession> Current
    {
        get
        {
            lock (_gate)
                return _current;
        }
    }

    // The read is inside the lock, so an older read never replaces a newer one.
    public void Refresh()
    {
        lock (_gate)
        {
            var result = _sessions.Read();
            Action apply = result switch
            {
                SessionReadings readings => () => Apply(readings.Sessions),
                SessionsUnavailableError error => () => ReportFailure(error),
                null => throw new UnreachableException(),
            };
            apply();
        }
    }

    public async IAsyncEnumerable<IReadOnlyList<UserSession>> Watch(
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        var subscriber = Subscribe();
        try
        {
            await foreach (var state in subscriber.Reader.ReadAllAsync(cancellationToken))
                yield return state;
        }
        finally
        {
            Unsubscribe(subscriber);
        }
    }

    private Channel<IReadOnlyList<UserSession>> Subscribe()
    {
        var subscriber = Channel.CreateBounded<IReadOnlyList<UserSession>>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest }
        );
        lock (_gate)
        {
            _subscribers.Add(subscriber);
            subscriber.Writer.TryWrite(_current);
        }

        return subscriber;
    }

    private void Unsubscribe(Channel<IReadOnlyList<UserSession>> subscriber)
    {
        lock (_gate)
            _subscribers.Remove(subscriber);
    }

    private void ReportFailure(SessionsUnavailableError error)
    {
        if (_readFailing)
            return;

        _readFailing = true;
        _logger.LogWarning("Reading the Windows sessions failed with error {Win32Error}.", error.Win32Error);
    }

    private void Apply(IReadOnlyList<SessionReading> readings)
    {
        ReportRecovery();
        var signedIn = readings.Where(reading => reading.SessionId != 0 && reading.UserSid is not null).ToList();
        ReportUnknownLockState(signedIn);
        Publish([.. signedIn.OrderBy(reading => reading.SessionId).Select(ToSession)]);
    }

    private void ReportRecovery()
    {
        if (!_readFailing)
            return;

        _readFailing = false;
        _logger.LogInformation("Reading the Windows sessions works again.");
    }

    // Only the console session: the lock state of the others does not affect accounting.
    private void ReportUnknownLockState(IReadOnlyList<SessionReading> readings)
    {
        var unknown = readings.FirstOrDefault(reading =>
            reading is { IsActiveConsole: true, LockState: SessionLockState.Unknown }
        );
        if (unknown is not null && unknown.SessionId != _unknownLockSessionId)
        {
            _logger.LogWarning(
                "Lock state of session {SessionId} is unknown, it counts as unlocked.",
                unknown.SessionId
            );
        }

        _unknownLockSessionId = unknown?.SessionId;
    }

    private void Publish(IReadOnlyList<UserSession> sessions)
    {
        if (sessions.SequenceEqual(_current))
            return;

        LogChanges(_current, sessions);
        _current = sessions;
        foreach (var subscriber in _subscribers)
            subscriber.Writer.TryWrite(sessions);
    }

    private void LogChanges(IReadOnlyList<UserSession> before, IReadOnlyList<UserSession> after)
    {
        foreach (var old in before.Where(old => !after.Any(session => IsSameSignIn(session, old))))
            _logger.LogInformation("Session {SessionId} ended.", old.SessionId);

        foreach (var session in after)
            LogChange(before.FirstOrDefault(old => IsSameSignIn(session, old)), session);
    }

    private void LogChange(UserSession? old, UserSession session)
    {
        if (old == session)
            return;

        var change = old is null ? "started" : "changed";
        _logger.LogInformation(
            "Session {SessionId} {Change}: active console {IsActiveConsole}, locked {IsLocked}.",
            session.SessionId,
            change,
            session.IsActiveConsole,
            session.IsLocked
        );
    }

    // A reused session number with another user is another session.
    private static bool IsSameSignIn(UserSession first, UserSession second) =>
        first.SessionId == second.SessionId && string.Equals(first.UserSid, second.UserSid, StringComparison.Ordinal);

    private static UserSession ToSession(SessionReading reading) =>
        new(reading.SessionId, reading.UserSid!, reading.IsActiveConsole, reading.LockState == SessionLockState.Locked);
}
