using System.ComponentModel.DataAnnotations;

namespace GameOver.Shared.Contracts.Devices;

public sealed record StartPairingRequest(
    [property: Required] string PublicKey,
    [property: Required, StringLength(100, MinimumLength = 1), RegularExpression(StartPairingRequest.Pattern)]
        string OsVersion,
    [property: Required, StringLength(50, MinimumLength = 1), RegularExpression(StartPairingRequest.Pattern)]
        string ClientVersion
)
{
    private const string Pattern = "^[0-9A-Za-z .()_+-]+$";

    public override string ToString() => nameof(StartPairingRequest);
}
