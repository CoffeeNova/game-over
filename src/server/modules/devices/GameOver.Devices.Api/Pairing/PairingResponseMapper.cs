using GameOver.Devices.Application.Pairing.Models;
using GameOver.Shared.Contracts.Devices;
using Riok.Mapperly.Abstractions;

namespace GameOver.Devices.Api.Pairing;

[Mapper]
internal static partial class PairingResponseMapper
{
    [MapProperty(
        nameof(PairingStartedModel.Interval),
        nameof(PairingRequestResponse.Interval),
        Use = nameof(ToSeconds)
    )]
    public static partial PairingRequestResponse ToResponse(PairingStartedModel started);

    public static PairingStatusResponse ToStatusResponse(PairingStatusModel status) =>
        status switch
        {
            PendingPairingStatus pending => new(
                PairingRequestStatus.Pending,
                pending.ExpiresAt,
                ToSeconds(pending.Interval)
            ),
            ExpiredPairingStatus => new(PairingRequestStatus.Expired),
            PairedPairingStatus paired => new(
                PairingRequestStatus.Paired,
                Identity: ToIdentityResponse(paired.Identity)
            ),
        };

    public static partial PairingPreviewResponse ToResponse(PairingPreviewModel preview);

    private static partial PairingIdentityResponse ToIdentityResponse(PairingIdentityModel identity);

    private static int ToSeconds(TimeSpan interval) => (int)interval.TotalSeconds;
}
