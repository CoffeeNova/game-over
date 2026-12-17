namespace GameOver.Devices.Application.Pairing.Models;

public sealed record PairingStartedModel(Guid PairingId, string UserCode, DateTimeOffset ExpiresAt, TimeSpan Interval)
{
    public override string ToString() => nameof(PairingStartedModel);
}
