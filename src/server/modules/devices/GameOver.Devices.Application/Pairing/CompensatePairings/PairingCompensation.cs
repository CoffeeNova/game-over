using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.Devices.Application.Pairing.CompensatePairings;

// Every row runs in a scope of its own, so a failed commit or an Identity transaction left open by an error result is
// disposed with that row and cannot affect the next one. A row that fails stays and the next hourly run repeats it.
internal sealed class PairingCompensation : IPairingCompensation
{
    private const int BatchSize = 200;

    private readonly IServiceScopeFactory _scopes;
    private readonly IReadRepository<PairingRequest> _reader;
    private readonly TimeProvider _clock;
    private readonly ILogger<PairingCompensation> _logger;

    public PairingCompensation(
        IServiceScopeFactory scopes,
        IReadRepository<PairingRequest> reader,
        TimeProvider clock,
        ILogger<PairingCompensation> logger
    )
    {
        _scopes = scopes;
        _reader = reader;
        _clock = clock;
        _logger = logger;
    }

    private DateTimeOffset Now => _clock.GetUtcNow();

    public async Task Run(CancellationToken cancellationToken)
    {
        var lapsed = await _reader.List(new LapsedClaimsAt(Now, BatchSize), cancellationToken);
        foreach (var pairingId in lapsed)
            await AbandonLapsed(pairingId, cancellationToken);

        var abandoned = await _reader.List(new AbandonedPairingsToRelease(Now, BatchSize), cancellationToken);
        foreach (var pairingId in abandoned)
            await ReleaseIdentity(pairingId, cancellationToken);
    }

    private async Task AbandonLapsed(Guid pairingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var pairing = await Load(scope, pairingId, cancellationToken);
        if (pairing is null || !TryAbandon(pairing))
            return;

        var result = await Commits(scope).Commit(cancellationToken);
        LogAbandoned(pairingId, result);
    }

    private bool TryAbandon(PairingRequest pairing) =>
        pairing.StateAt(Now) is PairingState.ClaimLapsed && pairing.Abandon(Now).Value is PairingRequest;

    private async Task ReleaseIdentity(Guid pairingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var pairing = await Load(scope, pairingId, cancellationToken);
        if (pairing?.DeviceId is not { } deviceId)
            return;

        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var deactivated = await identities.Deactivate(deviceId, cancellationToken);
        if (deactivated.Value is IdentityProviderUnavailableError)
            LogReleaseFailed(pairingId, deviceId);
        else
            await Release(scope, pairing, cancellationToken);
    }

    private async Task Release(AsyncServiceScope scope, PairingRequest pairing, CancellationToken cancellationToken)
    {
        if (pairing.ReleaseIdentity(Now).Value is not PairingRequest)
            return;

        var result = await Commits(scope).Commit(cancellationToken);
        LogReleased(pairing.Id, result);
    }

    private static async Task<PairingRequest?> Load(
        AsyncServiceScope scope,
        Guid pairingId,
        CancellationToken cancellationToken
    ) =>
        await scope
            .ServiceProvider.GetRequiredService<IRepository<PairingRequest>>()
            .GetById(pairingId, cancellationToken);

    private static IPairingCommits Commits(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IPairingCommits>();

    private void LogAbandoned(Guid pairingId, PairingCommitResult result) =>
        _logger.LogInformation(
            "Lapsed claim of pairing {PairingId} processed, committed {Committed}.",
            pairingId,
            result.Value is PairingCommitted
        );

    private void LogReleased(Guid pairingId, PairingCommitResult result) =>
        _logger.LogInformation(
            "Identity release of pairing {PairingId} processed, committed {Committed}.",
            pairingId,
            result.Value is PairingCommitted
        );

    private void LogReleaseFailed(Guid pairingId, Guid deviceId) =>
        _logger.LogWarning(
            "Releasing the identity of pairing {PairingId} device {DeviceId} failed.",
            pairingId,
            deviceId
        );
}
