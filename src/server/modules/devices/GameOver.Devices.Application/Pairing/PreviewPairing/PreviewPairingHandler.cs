using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Application.Pairing.StartPairing;
using GameOver.Devices.Domain.Pairing;
using Mediator;

namespace GameOver.Devices.Application.Pairing.PreviewPairing;

public sealed class PreviewPairingHandler : IQueryHandler<PreviewPairingQuery, PreviewPairingResult>
{
    private readonly ICallerContext _caller;
    private readonly IReadRepository<PairingRequest> _pairings;
    private readonly TimeProvider _clock;

    public PreviewPairingHandler(ICallerContext caller, IReadRepository<PairingRequest> pairings, TimeProvider clock)
    {
        _caller = caller;
        _pairings = pairings;
        _clock = clock;
    }

    public async ValueTask<PreviewPairingResult> Handle(PreviewPairingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!_caller.IsMemberOf(query.FamilyId))
            return new NotFoundError();

        if (UserCode.Parse(query.UserCode) is not UserCode code)
            return new PairingCodeError();

        var pairing = await _pairings.FirstOrDefault(new PairingsWithUserCode(code), cancellationToken);
        return pairing is null ? new PairingCodeError() : Preview(pairing, query.FamilyId);
    }

    private PreviewPairingResult Preview(PairingRequest pairing, Guid familyId)
    {
        var access = pairing.AccessFor(_caller.RequiredParentId, familyId, _clock.GetUtcNow());
        return access switch
        {
            PairingAccess.Claimable or PairingAccess.Resumable => new PairingPreviewModel(
                pairing.OsVersion,
                pairing.ClientVersion,
                pairing.StartedAt
            ),
            PairingAccess.CompletedByCaller or PairingAccess.LapsedByCaller or PairingAccess.Unavailable =>
                new PairingCodeError(),
            null => throw new UnreachableException(),
        };
    }
}
