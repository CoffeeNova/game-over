using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Domain.Pairing;
using Mediator;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Application.Pairing.Compensation;

public sealed class MarkPairingRevokedHandler : ICommandHandler<MarkPairingRevokedCommand, PairingRevocationRecordingResult>
{
    private readonly IRepository<PairingAggregate> _pairings;
    private readonly TimeProvider _clock;

    public MarkPairingRevokedHandler(IRepository<PairingAggregate> pairings, TimeProvider clock)
    {
        _pairings = pairings;
        _clock = clock;
    }

    public async ValueTask<PairingRevocationRecordingResult> Handle(
        MarkPairingRevokedCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);
        var pairing = await _pairings.GetById(command.PairingId, cancellationToken);
        var now = _clock.GetUtcNow();
        if (pairing is null || pairing.StateAt(now) is not PairingState.Failed)
            return new PairingRevocationRecordingConflict();
        if (pairing.MarkRevoked(now) is not PairingAggregate)
            throw new UnreachableException();
        return new PairingRevocationRecorded();
    }
}
