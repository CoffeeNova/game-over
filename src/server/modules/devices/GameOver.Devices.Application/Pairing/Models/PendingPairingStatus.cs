namespace GameOver.Devices.Application.Pairing.Models;

public sealed record PendingPairingStatus(DateTimeOffset ExpiresAt, TimeSpan Interval) : PairingStatusModel;
