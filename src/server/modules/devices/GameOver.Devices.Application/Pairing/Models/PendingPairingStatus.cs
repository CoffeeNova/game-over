namespace GameOver.Devices.Application.Pairing.Models;

/// <summary>An unconfirmed request with its expiry and recommended polling interval.</summary>
public sealed record PendingPairingStatus(DateTimeOffset ExpiresAt, TimeSpan Interval) : PairingStatusModel;
