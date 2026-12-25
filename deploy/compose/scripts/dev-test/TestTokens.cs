// Renews under the lock, so that two commands at the same time do not spend the same refresh token.
internal sealed class TestTokens
{
    private static readonly TimeSpan RenewBefore = TimeSpan.FromMinutes(2);
    private readonly StateStore _store;

    public TestTokens(StateStore store) => _store = store;

    public Task<string> ForParent(int number, CancellationToken cancellationToken) =>
        _store.Update(
            async state =>
            {
                var parent = state.Parent(number);
                if (parent.AccessToken is null || IsExpiring(parent.ExpiresAt))
                    parent.Keep(await NewTokens(parent, cancellationToken));
                return parent.AccessToken!;
            },
            cancellationToken
        );

    public Task<string> ForDevice(int number, CancellationToken cancellationToken) =>
        _store.Update(
            async state =>
            {
                var device = state.Device(number);
                if (device.AccessToken is null)
                    throw new ScriptFailure(
                        $"PC {number} has no token yet. Confirm its pairing, then run fake-device --finish {number}."
                    );

                if (IsExpiring(device.ExpiresAt))
                    device.Keep(await DeviceTokens.Request(device, cancellationToken));
                return device.AccessToken!;
            },
            cancellationToken
        );

    private static async Task<ParentTokens> NewTokens(TestParent parent, CancellationToken cancellationToken)
    {
        var renewed = parent.RefreshToken is null
            ? null
            : await ParentSignIn.Renew(parent.RefreshToken, cancellationToken);
        return renewed ?? await ParentSignIn.SignIn(parent.UserId, cancellationToken);
    }

    private static bool IsExpiring(DateTimeOffset? expiresAt) =>
        expiresAt is null || expiresAt < DateTimeOffset.UtcNow + RenewBefore;
}
