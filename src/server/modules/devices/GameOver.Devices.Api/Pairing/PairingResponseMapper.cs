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

    private static int ToSeconds(TimeSpan interval) => (int)interval.TotalSeconds;
}
