using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using Mediator;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Application.Pairing.Compensation;

public sealed class AbandonPairingHandler : ICommandHandler<AbandonPairingCommand, PairingAbandonmentResult>
{
    private readonly IRepository<PairingAggregate> _pairings;
    private readonly TimeProvider _clock;

    public AbandonPairingHandler(IRepository<PairingAggregate> pairings, TimeProvider clock)
    {
        _pairings = pairings;
        _clock = clock;
    }

    public async ValueTask<PairingAbandonmentResult> Handle(
        AbandonPairingCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);
        var pairing = await _pairings.GetById(command.PairingId, cancellationToken);
        var now = _clock.GetUtcNow();
        return PairingCompensationState.Read(pairing, now) switch
        {
            PairingStillProvisioning => Abandon(pairing ?? throw new UnreachableException(), command.Policy, now),
            PairingFailedForCompensation failed => failed,
            PairingAlreadyCompleted completed => completed,
            PairingAlreadyRevoked revoked => revoked,
            PairingNotClaimed unclaimed => unclaimed,
            PairingNotFound missing => missing,
            null => throw new UnreachableException(),
        };
    }

    private static PairingAbandonmentResult Abandon(
        PairingAggregate pairing,
        PairingAbandonmentPolicy policy,
        DateTimeOffset now
    )
    {
        var claimTime = pairing.ClaimedAt ?? throw new UnreachableException();
        var eligible = policy switch
        {
            PairingAbandonmentPolicy.AnyProvisioning => true,
            PairingAbandonmentPolicy.OverdueOnly => now >= claimTime + PairingAggregate.ProvisioningLifetime,
            _ => throw new ArgumentOutOfRangeException(nameof(policy)),
        };
        if (!eligible)
            return new PairingStillProvisioning();
        if (pairing.Abandon(now) is not PairingAggregate)
            throw new UnreachableException();
        return new PairingFailedForCompensation(pairing.DeviceId ?? throw new UnreachableException());
    }
}
