namespace GameOver.Devices.Application.Pairing.StartPairing;

public interface IStartPairing
{
    ValueTask<StartPairingResult> Run(StartPairingCommand command, CancellationToken cancellationToken);
}
