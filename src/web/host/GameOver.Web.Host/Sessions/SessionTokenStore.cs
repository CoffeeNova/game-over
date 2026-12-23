using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace GameOver.Web.Host.Sessions;

// Shares one token renewal between all requests that carry the same cookie: the provider accepts a refresh token only
// once. Holds tokens in memory only, for at most about the life of an access token.
internal sealed class SessionTokenStore : ISessionTokens, IDisposable
{
    private static readonly TimeSpan _renewBefore = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _refusalRetention = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan _unavailableRetention = TimeSpan.FromSeconds(10);

    // The longest life of an access token. After it only the refresh token could revive a session, and sign-out
    // revokes that one.
    private static readonly TimeSpan _endedRetention = TimeSpan.FromMinutes(15);

    private static readonly TimeSpan _cleanupInterval = TimeSpan.FromMinutes(1);

    private readonly IProviderTokens _provider;
    private readonly TimeProvider _time;
    private readonly ILogger<SessionTokenStore> _logger;

    // Without it the tokens of the last renewals would stay in the memory of a host that gets no requests.
    private readonly ITimer _cleanup;
    private readonly Lock _gate = new();

    // By the hash of the refresh token that the renewal used.
    private readonly Dictionary<string, Renewal> _renewals = [];
    private readonly Dictionary<string, DateTimeOffset> _endedSessions = [];

    public SessionTokenStore(IProviderTokens provider, TimeProvider time, ILogger<SessionTokenStore> logger)
    {
        _provider = provider;
        _time = time;
        _logger = logger;
        _cleanup = time.CreateTimer(_ => RemoveExpired(), null, _cleanupInterval, _cleanupInterval);
    }

    public async Task<CurrentTokensResult> GetCurrent(PanelSession session, CancellationToken cancellationToken)
    {
        var tokens = session.Tokens;
        var waited = false;
        while (true)
        {
            var step = NextStep(session, tokens, waited);
            if (step is Finished finished)
                return finished.Result;

            var pending = (PendingRenewal)step.Value!;
            waited = pending.IsRunning;
            var result = await pending.Task.WaitAsync(cancellationToken);
            if (result is not SessionTokens renewed)
                return AfterFailure(session, tokens, result);

            tokens = renewed;
        }
    }

    public async Task<SessionTokens> End(PanelSession session)
    {
        lock (_gate)
        {
            _endedSessions[session.Id] = _time.GetUtcNow() + _endedRetention;
        }

        var tokens = session.Tokens;
        while (FindRenewal(tokens) is { } renewal && await TokensOf(renewal) is { } newer)
            tokens = newer;

        return tokens;
    }

    public bool IsEnded(string sessionId)
    {
        lock (_gate)
            return HasEndedMark(sessionId);
    }

    public void Dispose() => _cleanup.Dispose();

    // One atomic step, so parallel requests start exactly one renewal and an ended session starts none.
    private Step NextStep(PanelSession session, SessionTokens tokens, bool waited)
    {
        lock (_gate)
        {
            if (HasEndedMark(session.Id))
                return new Finished(new SessionRefusedError());

            var remaining = tokens.ExpiresAt - _time.GetUtcNow();
            if (remaining > _renewBefore || (waited && remaining > TimeSpan.Zero))
                return new Finished(tokens);

            // The provider's new tokens are already expired. Asking again would only repeat that.
            if (waited)
                return new Finished(new ProviderUnavailableError());

            var renewal = Find(KeyOf(tokens)) ?? Start(tokens, session.Subject);
            return new PendingRenewal(renewal.Task, IsRunning: !renewal.Task.IsCompleted);
        }
    }

    private CurrentTokensResult AfterFailure(PanelSession session, SessionTokens tokens, RenewalResult failure)
    {
        lock (_gate)
        {
            if (HasEndedMark(session.Id))
                return new SessionRefusedError();

            if (tokens.ExpiresAt > _time.GetUtcNow())
                return tokens;
        }

        return failure switch
        {
            SessionTokens renewed => renewed,
            SessionRefusedError refused => refused,
            ProviderUnavailableError unavailable => unavailable,
            null => throw new UnreachableException(),
        };
    }

    private Renewal? FindRenewal(SessionTokens tokens)
    {
        lock (_gate)
            return Find(KeyOf(tokens));
    }

    private Renewal? Find(string key) =>
        _renewals.TryGetValue(key, out var renewal) && !IsExpired(renewal) ? renewal : null;

    private Renewal Start(SessionTokens tokens, string subject)
    {
        var key = KeyOf(tokens);

        // Task.Run keeps the provider call out of the lock.
        var renewal = new Renewal(started => Task.Run(() => Run(key, started, tokens, subject)));
        _renewals[key] = renewal;
        return renewal;
    }

    private async Task<RenewalResult> Run(string key, Renewal renewal, SessionTokens tokens, string subject)
    {
        try
        {
            var result = await _provider.Renew(tokens, subject);
            lock (_gate)
                renewal.ForgetAt = ForgetAt(result);

            return result;
        }
        catch (Exception exception)
        {
            // Every waiting request may be gone, and then nobody else sees the exception.
            _logger.LogError("Token renewal failed unexpectedly with {ExceptionType}", exception.GetType().Name);
            lock (_gate)
                _renewals.Remove(key);

            throw;
        }
    }

    private DateTimeOffset ForgetAt(RenewalResult result) =>
        result switch
        {
            SessionTokens renewed => renewed.ExpiresAt,
            SessionRefusedError => _time.GetUtcNow() + _refusalRetention,
            ProviderUnavailableError => _time.GetUtcNow() + _unavailableRetention,
            null => throw new UnreachableException(),
        };

    // Null when the renewal failed.
    private static async Task<SessionTokens?> TokensOf(Renewal renewal)
    {
        await ((Task)renewal.Task).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!renewal.Task.IsCompletedSuccessfully)
            return null;

        var result = await renewal.Task;
        return result is SessionTokens tokens ? tokens : null;
    }

    private bool HasEndedMark(string sessionId) =>
        _endedSessions.TryGetValue(sessionId, out var forgetAt) && forgetAt > _time.GetUtcNow();

    // A running renewal has no time yet and never expires.
    private bool IsExpired(Renewal renewal) => renewal.ForgetAt <= _time.GetUtcNow();

    private void RemoveExpired()
    {
        lock (_gate)
        {
            foreach (var key in _renewals.Where(pair => IsExpired(pair.Value)).Select(pair => pair.Key).ToList())
                _renewals.Remove(key);

            foreach (var id in _endedSessions.Keys.Where(id => !HasEndedMark(id)).ToList())
                _endedSessions.Remove(id);
        }
    }

    private static string KeyOf(SessionTokens tokens) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tokens.RefreshToken)));

    private sealed class Renewal
    {
        public Renewal(Func<Renewal, Task<RenewalResult>> start)
        {
            Task = start(this);
        }

        public Task<RenewalResult> Task { get; }

        public DateTimeOffset? ForgetAt { get; set; }
    }

    private sealed record Finished(CurrentTokensResult Result);

    private sealed record PendingRenewal(Task<RenewalResult> Task, bool IsRunning);

    private union Step(Finished, PendingRenewal);
}
