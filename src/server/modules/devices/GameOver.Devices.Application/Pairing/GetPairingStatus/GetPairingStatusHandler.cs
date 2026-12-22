using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Mediator;

namespace GameOver.Devices.Application.Pairing.GetPairingStatus;

public sealed class GetPairingStatusHandler : IQueryHandler<GetPairingStatusQuery, GetPairingStatusResult>
{
    private readonly IReadRepository<PairingRequest> _pairings;
    private readonly IDeviceIdentities _identities;
    private readonly TimeProvider _clock;

    public GetPairingStatusHandler(
        IReadRepository<PairingRequest> pairings,
        IDeviceIdentities identities,
        TimeProvider clock
    )
    {
        _pairings = pairings;
        _identities = identities;
        _clock = clock;
    }

    public async ValueTask<GetPairingStatusResult> Handle(
        GetPairingStatusQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        var pairing = await _pairings.GetById(query.PairingId, cancellationToken);
        if (pairing is null)
            return new NotFoundError();

        return pairing.StateAt(_clock.GetUtcNow()) switch
        {
            PairingState.Pending => new PendingPairingStatus(pairing.ExpiresAt, PairingRequest.PollInterval),
            PairingState.Claimed => new PendingPairingStatus(
                (pairing.ConfirmedAt ?? throw new UnreachableException()) + PairingRequest.CompletionWindow,
                PairingRequest.PollInterval
            ),
            PairingState.Expired or PairingState.ClaimLapsed or PairingState.Abandoned => new ExpiredPairingStatus(),
            PairingState.Completed => await FindIdentity(
                pairing.DeviceId ?? throw new UnreachableException(),
                cancellationToken
            ),
            _ => throw new UnreachableException(),
        };
    }

    private async Task<PairingStatusModel> FindIdentity(Guid deviceId, CancellationToken cancellationToken)
    {
        var identity = await _identities.Find(deviceId, cancellationToken);
        return identity switch
        {
            DeviceIdentityModel found => new PairedPairingStatus(PairingMapper.ToModel(found)),
            NotFoundError => new ExpiredPairingStatus(),
            null => throw new UnreachableException(),
        };
    }
}
