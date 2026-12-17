using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Application.Pairing.StartPairing;

public sealed class StartPairingHandler : ICommandHandler<StartPairingCommand, StartPairingResult>
{
    private readonly IRepository<PairingAggregate> _pairings;
    private readonly IDevicePublicKeys _keys;
    private readonly IUserCodeGenerator _codes;
    private readonly TimeProvider _clock;
    private readonly IOptions<PairingOptions> _options;
    private readonly ILogger<StartPairingHandler> _logger;

    private const int MaxCodeAttempts = 4;

    public StartPairingHandler(
        IRepository<PairingAggregate> pairings,
        IDevicePublicKeys keys,
        IUserCodeGenerator codes,
        TimeProvider clock,
        IOptions<PairingOptions> options,
        ILogger<StartPairingHandler> logger
    )
    {
        _pairings = pairings;
        _keys = keys;
        _codes = codes;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    public async ValueTask<StartPairingResult> Handle(StartPairingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var now = _clock.GetUtcNow();
        if (await HasReachedCapacity(now, cancellationToken))
            return new PairingCapacityError();
        var normalized = _keys.Normalize(command.PublicKey);
        if (normalized is ValidationError invalidKey)
            return invalidKey;
        if (normalized is not NormalizedDevicePublicKey key)
            throw new UnreachableException();

        var code = await FreeCode(cancellationToken);
        return PairingAggregate.Start(code, key.Pem, command.OsVersion, command.ClientVersion, now) switch
        {
            PairingAggregate pairing => Store(pairing, code),
            ValidationError invalid => invalid,
            null => throw new UnreachableException(),
        };
    }

    private async Task<bool> HasReachedCapacity(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var maxPending = _options.Value.MaxPending;
        if (await _pairings.Count(new PendingPairingsAt(now), cancellationToken) < maxPending)
            return false;

        _logger.LogWarning(
            "Pairing start refused at the configured capacity of {MaxPending} pending requests.",
            maxPending
        );
        return true;
    }

    // The unique index on user_code stays the final guard: two concurrent starts that draw the same free code fail
    // one insert, and that PC starts again.
    private async Task<UserCode> FreeCode(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxCodeAttempts; attempt++)
        {
            var code = _codes.Generate();
            if (!await _pairings.Any(new PairingsWithUserCode(code), cancellationToken))
                return code;
        }

        throw new InvalidOperationException($"No free pairing code was found in {MaxCodeAttempts} attempts.");
    }

    private PairingStartedModel Store(PairingAggregate pairing, UserCode code)
    {
        _pairings.Add(pairing);
        _logger.LogInformation("Started pairing {PairingId}.", pairing.Id);
        return new PairingStartedModel(pairing.Id, code.Display, pairing.ExpiresAt, PairingAggregate.PollInterval);
    }
}
