using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Mediator;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Application.Pairing.GetPairingStatus;

/// <summary>Resolves confirmed requests against the current active device identity.</summary>
public sealed class GetPairingStatusHandler : IQueryHandler<GetPairingStatusQuery, GetPairingStatusResult>
{
    private readonly IReadRepository<PairingAggregate> _pairings;
    private readonly IDeviceIdentities _identities;
    private readonly TimeProvider _clock;

    public GetPairingStatusHandler(
        IReadRepository<PairingAggregate> pairings,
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
        var pairing = await _pairings.FirstOrDefault(new PairingById(query.PairingId), cancellationToken);
        if (pairing is null)
            return new NotFoundError();

        var now = _clock.GetUtcNow();
        if (
            pairing.StateAt(now) is PairingState.Provisioning
            && now >= (pairing.ClaimedAt ?? throw new UnreachableException()) + PairingAggregate.ProvisioningLifetime
        )
        {
            return new PairingProvisioningOverdue();
        }

        return pairing.StateAt(now) switch
        {
            PairingState.Pending => new PendingPairingStatus(pairing.ExpiresAt, PairingAggregate.PollInterval),
            PairingState.Expired => new ExpiredPairingStatus(),
            PairingState.Provisioning => new PendingPairingStatus(
                (pairing.ClaimedAt ?? throw new UnreachableException()) + PairingAggregate.ProvisioningLifetime,
                PairingAggregate.PollInterval
            ),
            PairingState.Failed => new ExpiredPairingStatus(),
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
