using System.Runtime.CompilerServices;
using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.Devices.Application.Pairing.CompensatePairings;

// Every row runs in a scope of its own, so a failed commit or an Identity transaction left open by an error result is
// disposed with that row and cannot affect the next one. A row that fails stays, the run moves past it by ID, and the
// next run repeats it.
internal sealed class PairingCompensation : IPairingCompensation
{
    private static readonly TimeSpan _timeLimit = TimeSpan.FromMinutes(10);
    private readonly IServiceScopeFactory _scopes;
    private readonly IReadRepository<PairingRequest> _reader;
    private readonly TimeProvider _clock;
    private readonly ILogger<PairingCompensation> _logger;
    private const int BatchSize = 200;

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

    public async Task<PairingCompensationResult> Run(CancellationToken cancellationToken)
    {
        var startedAt = Now;
        var failedRows = await HandleQueues(startedAt, cancellationToken);
        await ReportBacklog("lapsed claims", new LapsedClaimsByAge(startedAt), startedAt, cancellationToken);
        await ReportBacklog(
            "identities to release",
            new AbandonedPairingsByAge(startedAt),
            startedAt,
            cancellationToken
        );
        if (failedRows > 0)
            return new PairingCompensationError(failedRows);

        return new PairingsCompensated();
    }

    private async Task<int> HandleQueues(DateTimeOffset startedAt, CancellationToken cancellationToken)
    {
        var startTimestamp = _clock.GetTimestamp();
        var failedClaims = await HandleQueue(
            afterId => new LapsedClaimsAt(startedAt, afterId, BatchSize),
            AbandonLapsed,
            startTimestamp,
            cancellationToken
        );
        var failedReleases = await HandleQueue(
            afterId => new AbandonedPairingsToRelease(startedAt, afterId, BatchSize),
            ReleaseIdentity,
            startTimestamp,
            cancellationToken
        );
        return failedClaims + failedReleases;
    }

    private async Task<int> HandleQueue(
        Func<Guid, ISpecification<PairingRequest, Guid>> pageAfter,
        Func<Guid, CancellationToken, Task<RowOutcome>> handle,
        long startTimestamp,
        CancellationToken cancellationToken
    )
    {
        var failedRows = 0;
        await foreach (var pairingId in Rows(pageAfter, cancellationToken))
        {
            if (_clock.GetElapsedTime(startTimestamp) >= _timeLimit)
                break;
            if (await HandleIsolated(pairingId, handle, cancellationToken) is RowOutcome.Failed)
                failedRows++;
        }

        return failedRows;
    }

    private async IAsyncEnumerable<Guid> Rows(
        Func<Guid, ISpecification<PairingRequest, Guid>> pageAfter,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        var page = await _reader.List(pageAfter(Guid.Empty), cancellationToken);
        while (page.Count > 0)
        {
            foreach (var pairingId in page)
                yield return pairingId;

            page = await _reader.List(pageAfter(page[^1]), cancellationToken);
        }
    }

    private async Task<RowOutcome> HandleIsolated(
        Guid pairingId,
        Func<Guid, CancellationToken, Task<RowOutcome>> handle,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await handle(pairingId, cancellationToken);
        }
#pragma warning disable CA1031 // One row must not block the others; it is logged and the run ends as failed (ADR-0022).
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            _logger.LogError(exception, "Compensating pairing {PairingId} failed.", pairingId);
            return RowOutcome.Failed;
        }
    }

    private async Task<RowOutcome> AbandonLapsed(Guid pairingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var pairing = await Load(scope, pairingId, cancellationToken);
        if (pairing is null || !TryAbandon(pairing))
            return RowOutcome.Done;

        var result = await Commits(scope).Commit(cancellationToken);
        LogAbandoned(pairingId, result);
        return RowOutcome.Done;
    }

    private bool TryAbandon(PairingRequest pairing) =>
        pairing.StateAt(Now) is PairingState.ClaimLapsed && pairing.Abandon(Now).Value is PairingRequest;

    private async Task<RowOutcome> ReleaseIdentity(Guid pairingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var pairing = await Load(scope, pairingId, cancellationToken);
        if (pairing?.DeviceId is not { } deviceId)
            return RowOutcome.Done;

        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var deactivated = await identities.Deactivate(deviceId, cancellationToken);
        if (deactivated.Value is IdentityProviderUnavailableError)
        {
            LogReleaseFailed(pairingId, deviceId);
            return RowOutcome.Failed;
        }

        await Release(scope, pairing, cancellationToken);
        return RowOutcome.Done;
    }

    private async Task Release(AsyncServiceScope scope, PairingRequest pairing, CancellationToken cancellationToken)
    {
        if (pairing.ReleaseIdentity(Now).Value is not PairingRequest)
            return;

        var result = await Commits(scope).Commit(cancellationToken);
        LogReleased(pairing.Id, result);
    }

    private async Task ReportBacklog(
        string queue,
        ISpecification<PairingRequest, DateTimeOffset?> byAge,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken
    )
    {
        var count = await _reader.Count(byAge, cancellationToken);
        if (count == 0)
            return;

        var oldest = await _reader.FirstOrDefault(byAge, cancellationToken);
        _logger.LogWarning(
            "Pairing compensation left {PairingCount} rows in the queue {Queue}, the oldest is {OldestAge} old.",
            count,
            queue,
            startedAt - oldest
        );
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

    private enum RowOutcome
    {
        Done,
        Failed,
    }
}
