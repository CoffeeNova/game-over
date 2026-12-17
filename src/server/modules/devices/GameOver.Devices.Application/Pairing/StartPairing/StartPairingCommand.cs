using Mediator;

namespace GameOver.Devices.Application.Pairing.StartPairing;

public sealed record StartPairingCommand(string PublicKey, string OsVersion, string ClientVersion)
    : ICommand<StartPairingResult>
{
    public override string ToString() => nameof(StartPairingCommand);
}
