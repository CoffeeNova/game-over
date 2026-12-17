using System.Diagnostics;
using GameOver.Devices.Application.Pairing.Models;
using Microsoft.Extensions.Logging;

namespace GameOver.Devices.Application.Pairing.StartPairing;

internal sealed class StartPairing : IStartPairing
{
    private readonly IStartPairingAttempt _attempt;
    private readonly ILogger<StartPairing> _logger;

    private const int MaxAttempts = 4;

    public StartPairing(IStartPairingAttempt attempt, ILogger<StartPairing> logger)
    {
        _attempt = attempt;
        _logger = logger;
    }

    public async ValueTask<StartPairingResult> Run(StartPairingCommand command, CancellationToken cancellationToken)
    {
        for (var index = 0; index < MaxAttempts; index++)
        {
            var attempt = await _attempt.Run(command, cancellationToken);
            if (attempt is StartPairingCompleted completed)
                return Report(completed.Result);
            if (attempt.Value is null)
                throw new UnreachableException();
        }

        throw new InvalidOperationException("Could not allocate a unique pairing code within the attempt limit.");
    }

    private StartPairingResult Report(StartPairingResult result)
    {
        if (result is PairingStartedModel started)
            _logger.LogInformation("Started pairing {PairingId}.", started.PairingId);
        return result;
    }
}
