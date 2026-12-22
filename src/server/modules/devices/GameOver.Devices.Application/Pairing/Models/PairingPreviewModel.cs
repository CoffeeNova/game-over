namespace GameOver.Devices.Application.Pairing.Models;

public sealed record PairingPreviewModel(string OsVersion, string ClientVersion, DateTimeOffset StartedAt)
{
    public override string ToString() => nameof(PairingPreviewModel);
}
