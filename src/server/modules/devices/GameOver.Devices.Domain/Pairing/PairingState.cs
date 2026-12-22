namespace GameOver.Devices.Domain.Pairing;

public enum PairingState
{
    Pending,
    Expired,
    Claimed,
    ClaimLapsed,
    Completed,
    Abandoned,
}
