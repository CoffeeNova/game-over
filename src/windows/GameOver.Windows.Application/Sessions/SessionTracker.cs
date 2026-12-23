using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using GameOver.Windows.Application.Accounting;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Application.Sessions;

internal sealed class SessionTracker : ISessionTracker
{
    private readonly ISessionReader _reader;
    private readonly IUnbiasedClock _clock;
    private readonly ILogger<SessionTracker> _logger;
    private readonly Lock _refreshGate = new();
    private readonly Lock _subscribersGate = new();
    private readonly List<Channel<IReadOnlyList<UserSession>>> _subscribers = [];
    private volatile IReadOnlyList<UserSession> _current = [];
    private long _readAtTicks = NeverRead;
    private bool _readFailing;
    private (int SessionId, string UserSid)? _unknownLockSignIn;
    private IReadOnlyList<UnreadSession> _unread = [];

    private const long NeverRead = -1;

    public SessionTracker(ISessionReader reader, IUnbiasedClock clock, ILogger<SessionTracker> logger)
    {
        _reader = reader;
        _clock = clock;
        _logger = logger;
    }

    // Without the lock, so a read that does not return cannot stall the consumers.
    public IReadOnlyList<UserSession> Current => _current;

    // Without the lock, for the same reason.
    public TimeSpan? StateAge
    {
        get
        {
            var readAt = Volatile.Read(ref _readAtTicks);
            return readAt == NeverRead ? null : _clock.Elapsed - TimeSpan.FromTicks(readAt);
        }
    }

    // The read is inside the lock, so an older read never replaces a newer one.
    // Subscribers have their own lock, because a read may not return.
    public void Refresh()
    {
        lock (_refreshGate)
        {
            var result = _reader.Read();
            Action apply = result switch
            {
                SessionReadings readings => () => Apply(readings),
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
        lock (_subscribersGate)
        {
            _subscribers.Add(subscriber);
            subscriber.Writer.TryWrite(_current);
        }

        return subscriber;
    }

    private void Unsubscribe(Channel<IReadOnlyList<UserSession>> subscriber)
    {
        lock (_subscribersGate)
            _subscribers.Remove(subscriber);
    }

    private void ReportFailure(SessionsUnavailableError error)
    {
        if (_readFailing)
            return;

        _readFailing = true;
        _logger.LogWarning("Reading the Windows sessions failed with error {Win32Error}.", error.Win32Error);
    }

    private void Apply(SessionReadings readings)
    {
        var readAt = _clock.Elapsed;
        ReportRecovery();
        ReportUnread(readings.Unread);
        var tracked = SignedInSessions(readings.Sessions).Concat(KeptSessions(readings.Unread)).ToList();
        ReportUnknownLockState(tracked);
        Publish([.. tracked.Select(item => item.Session).OrderBy(session => session.SessionId)]);
        Volatile.Write(ref _readAtTicks, readAt.Ticks);
    }

    private static IEnumerable<TrackedSession> SignedInSessions(IReadOnlyList<SessionReading> readings) =>
        from reading in readings
        where reading.SessionId != 0 && reading.UserSid is not null
        select new TrackedSession(ToSession(reading), reading.LockState);

    private void ReportUnread(IReadOnlyList<UnreadSession> unread)
    {
        foreach (var session in unread.Where(session => !WasUnread(session)))
        {
            _logger.LogWarning(
                "Reading the user of session {SessionId} failed with error {Win32Error}.",
                session.SessionId,
                session.Win32Error
            );
        }

        _unread = unread;
    }

    private bool WasUnread(UnreadSession session) =>
        _unread.Any(old => old.SessionId == session.SessionId && old.Win32Error == session.Win32Error);

    // Only the user is carried over: the console and lock state of the session are current.
    private IEnumerable<TrackedSession> KeptSessions(IReadOnlyList<UnreadSession> unread) =>
        from session in unread
        join old in _current on session.SessionId equals old.SessionId
        let kept = old with
        {
            IsActiveConsole = session.IsActiveConsole,
            IsLocked = session.LockState == SessionLockState.Locked,
        }
        select new TrackedSession(kept, session.LockState);

    private void ReportRecovery()
    {
        if (!_readFailing)
            return;

        _readFailing = false;
        _logger.LogInformation("Reading the Windows sessions works again.");
    }

    // Only the console session: the lock state of the others does not affect accounting.
    private void ReportUnknownLockState(IReadOnlyList<TrackedSession> tracked)
    {
        var unknown = tracked.FirstOrDefault(item =>
            item is { Session.IsActiveConsole: true, LockState: SessionLockState.Unknown }
        );
        (int SessionId, string UserSid)? signIn = unknown is null
            ? null
            : (unknown.Session.SessionId, unknown.Session.UserSid);
        if (signIn is { } current && signIn != _unknownLockSignIn)
        {
            _logger.LogWarning(
                "Lock state of session {SessionId} is unknown, it counts as unlocked.",
                current.SessionId
            );
        }

        _unknownLockSignIn = signIn;
    }

    private void Publish(IReadOnlyList<UserSession> sessions)
    {
        if (sessions.SequenceEqual(_current))
            return;

        LogChanges(_current, sessions);
        lock (_subscribersGate)
        {
            _current = sessions;
            foreach (var subscriber in _subscribers)
                subscriber.Writer.TryWrite(sessions);
        }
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

    // The lock state as read: UserSession cannot tell an unknown one from unlocked.
    private sealed record TrackedSession(UserSession Session, SessionLockState LockState);
}
