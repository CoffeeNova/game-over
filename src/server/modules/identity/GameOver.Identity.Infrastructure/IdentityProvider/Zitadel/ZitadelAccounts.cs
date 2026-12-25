using GameOver.Identity.Application.IdentityProvider;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal sealed class ZitadelAccounts : IIdentityProviderAccounts
{
    private readonly IZitadelClient _zitadel;
    private readonly IOptions<IdentityProviderOptions> _options;

    private const int MaxSessionRounds = 10;

    public ZitadelAccounts(IZitadelClient zitadel, IOptions<IdentityProviderOptions> options)
    {
        _zitadel = zitadel;
        _options = options;
    }

    public async Task DeleteAccount(ProviderAccount account, CancellationToken cancellationToken)
    {
        CheckIssuer(account);
        await _zitadel.DeleteUser(account.Subject, cancellationToken);
    }

    public async Task EndSessions(ProviderAccount account, CancellationToken cancellationToken)
    {
        CheckIssuer(account);
        for (var round = 0; round < MaxSessionRounds; round++)
        {
            var sessions = await _zitadel.SearchSessions(account.Subject, cancellationToken);
            if (sessions.Count == 0)
                return;
            foreach (var session in sessions)
                await _zitadel.DeleteSession(session, cancellationToken);
        }
        var remaining = await _zitadel.SearchSessions(account.Subject, cancellationToken);
        if (remaining.Count > 0)
        {
            throw new InvalidOperationException(
                "Identity provider session search exceeded the maximum number of rounds."
            );
        }
    }

    private void CheckIssuer(ProviderAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (!string.Equals(account.Issuer, _options.Value.Issuer, StringComparison.Ordinal))
            throw new InvalidOperationException("Identity provider issuer does not match the configured authority.");
    }
}
