using System.ComponentModel.DataAnnotations;

namespace GameOver.Shared.Contracts.Devices;

public sealed record StartPairingRequest(
    [property: Required] string PublicKey,
    [property:
        Required,
        StringLength(ClientVersionFields.OsVersionMaxLength, MinimumLength = 1),
        RegularExpression(ClientVersionFields.Pattern)
    ]
        string OsVersion,
    [property:
        Required,
        StringLength(ClientVersionFields.ClientVersionMaxLength, MinimumLength = 1),
        RegularExpression(ClientVersionFields.Pattern)
    ]
        string ClientVersion
)
{
    public override string ToString() => nameof(StartPairingRequest);
}
