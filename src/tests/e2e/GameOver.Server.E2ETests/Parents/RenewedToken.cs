namespace GameOver.Server.E2ETests.Parents;

internal sealed class RenewedToken
{
    // Access tokens live 15 minutes, so a returned token stays valid for at least 5 more.
    private static readonly TimeSpan _maxAge = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _clock;
    private readonly Func<CancellationToken, Task<string>> _renew;
    private string _token;
    private long _receivedAt;

    public RenewedToken(string token, TimeProvider clock, Func<CancellationToken, Task<string>> renew)
    {
        _token = token;
        _clock = clock;
        _renew = renew;
        _receivedAt = clock.GetTimestamp();
    }

    public async Task<string> Get(CancellationToken cancellationToken)
    {
        if (_clock.GetElapsedTime(_receivedAt) >= _maxAge)
            Replace(await _renew(cancellationToken));
        return _token;
    }

    public void Replace(string token)
    {
        _token = token;
        _receivedAt = _clock.GetTimestamp();
    }
}
