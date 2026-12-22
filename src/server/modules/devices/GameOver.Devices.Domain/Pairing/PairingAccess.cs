namespace GameOver.Devices.Domain.Pairing;

public closed record PairingAccess
{
    public sealed record Claimable : PairingAccess;

    public sealed record Resumable : PairingAccess;

    public sealed record CompletedByCaller : PairingAccess;

    public sealed record LapsedByCaller : PairingAccess;

    public sealed record Unavailable : PairingAccess;
}
