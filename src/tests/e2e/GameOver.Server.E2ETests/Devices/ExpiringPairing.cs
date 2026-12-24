using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Devices;

internal sealed record ExpiringPairing(SimulatedPc Pc, PairingRequestResponse Pairing)
{
    private static readonly TimeSpan _pollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _maxDelay = TimeSpan.FromMinutes(1);

    public async Task WaitUntilExpired(CancellationToken cancellationToken)
    {
        var remaining = Pairing.ExpiresAt - DateTimeOffset.UtcNow;
        if (remaining > TimeSpan.Zero)
            await Task.Delay(remaining, cancellationToken);
        if (!await Polling.Until(IsNotPending, _maxDelay, _pollInterval, cancellationToken))
            throw new TimeoutException("The pairing is still pending after its expiry.");
    }

    // The pairing holds an active code.
    public override string ToString() => nameof(ExpiringPairing);

    private async Task<bool> IsNotPending(CancellationToken cancellationToken)
    {
        var status = await Pc.PollStatus(cancellationToken);
        return status.Status != "pending";
    }
}
