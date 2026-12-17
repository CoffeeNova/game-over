using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Domain.Devices;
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

        return _keys.Normalize(command.PublicKey) switch
        {
            NormalizedDevicePublicKey key => Add(command, key.Pem, now),
            ValidationError invalid => invalid,
            null => throw new UnreachableException(),
        };
    }

    private async Task<bool> HasReachedCapacity(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var maxPending = _options.Value.MaxPending;
        var pending = await _pairings.Count(new PendingPairingsAt(now), cancellationToken);
        if (pending < maxPending)
            return false;

        _logger.LogWarning(
            "Pairing start refused at the configured capacity of {MaxPending} pending requests.",
            maxPending
        );
        return true;
    }

    private StartPairingResult Add(StartPairingCommand command, string pem, DateTimeOffset now)
    {
        if (ClientVersions.Validate(command.OsVersion, command.ClientVersion) is ValidationError invalidVersions)
            return invalidVersions;

        var code = _codes.Generate();
        var result = PairingAggregate.Start(code, pem, command.OsVersion, command.ClientVersion, now);
        return result switch
        {
            PairingAggregate pairing => Store(pairing, code),
            ValidationError invalid => invalid,
            null => throw new UnreachableException(),
        };
    }

    private PairingStartedModel Store(PairingAggregate pairing, UserCode code)
    {
        _pairings.Add(pairing);
        return new PairingStartedModel(pairing.Id, code.Display, pairing.ExpiresAt, PairingAggregate.PollInterval);
    }
}
