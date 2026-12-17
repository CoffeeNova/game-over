namespace GameOver.Devices.Application.Pairing.Models;

/// <summary>A confirmed request with an active device identity.</summary>
public sealed record PairedPairingStatus(PairingIdentityModel Identity) : PairingStatusModel;
