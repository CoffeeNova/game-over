using System.Net;
using GameOver.Server.E2ETests.Api.Models;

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
        while (await IsPending(cancellationToken))
        {
            if (DateTimeOffset.UtcNow >= Pairing.ExpiresAt + _maxDelay)
                throw new TimeoutException("The pairing is still pending after its expiry.");
            await Task.Delay(_pollInterval, cancellationToken);
        }
    }

    // The pairing holds an active code.
    public override string ToString() => nameof(ExpiringPairing);

    private async Task<bool> IsPending(CancellationToken cancellationToken)
    {
        var reply = await Pc.Poll(cancellationToken);
        return reply.Require(HttpStatusCode.OK, "Polling a pairing").Read<PairingStatusResponse>().Status == "pending";
    }
}
