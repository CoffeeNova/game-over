using GameOver.BuildingBlocks.Application.Data;
using Mediator;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Application.Pairing.Compensation;

public sealed class ReadPairingForCompensationHandler
    : IQueryHandler<ReadPairingForCompensationQuery, PairingCompensationReadResult>
{
    private readonly IReadRepository<PairingAggregate> _pairings;
    private readonly TimeProvider _clock;

    public ReadPairingForCompensationHandler(IReadRepository<PairingAggregate> pairings, TimeProvider clock)
    {
        _pairings = pairings;
        _clock = clock;
    }

    public async ValueTask<PairingCompensationReadResult> Handle(
        ReadPairingForCompensationQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        var pairing = await _pairings.GetById(query.PairingId, cancellationToken);
        return PairingCompensationState.Read(pairing, _clock.GetUtcNow());
    }
}
