namespace GameOver.Devices.Application.Pairing.StartPairing;

public interface IStartPairingAttempt
{
    ValueTask<StartPairingAttemptResult> Run(StartPairingCommand command, CancellationToken cancellationToken);
}
