using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Devices.Application.Pairing.Compensation;
using GameOver.Devices.Infrastructure.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Infrastructure.Pairing;

internal sealed class PairingCompensationAttempts : IPairingCompensationAttempts
{
    private readonly IServiceScopeFactory _scopes;

    public PairingCompensationAttempts(IServiceScopeFactory scopes)
    {
        _scopes = scopes;
    }

    public ValueTask<PairingAbandonmentResult> Abandon(Guid pairingId, CancellationToken cancellationToken) =>
        Abandon(pairingId, PairingLockMode.Wait, PairingAbandonmentPolicy.AnyProvisioning, cancellationToken);

    public ValueTask<PairingAbandonmentResult> TryAbandon(Guid pairingId, CancellationToken cancellationToken) =>
        Abandon(pairingId, PairingLockMode.Try, PairingAbandonmentPolicy.OverdueOnly, cancellationToken);

    public async ValueTask<PairingCompensationReadResult> Read(Guid pairingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        return await mediator.Send(new ReadPairingForCompensationQuery(pairingId), cancellationToken);
    }

    public ValueTask<PairingRevocationRecordingResult> MarkRevoked(Guid pairingId, CancellationToken cancellationToken) =>
        MarkRevoked(pairingId, PairingLockMode.Wait, cancellationToken);

    public ValueTask<PairingRevocationRecordingResult> TryMarkRevoked(Guid pairingId, CancellationToken cancellationToken) =>
        MarkRevoked(pairingId, PairingLockMode.Try, cancellationToken);

    private async ValueTask<PairingAbandonmentResult> Abandon(
        Guid pairingId,
        PairingLockMode mode,
        PairingAbandonmentPolicy policy,
        CancellationToken cancellationToken
    )
    {
        await using var scope = _scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<DevicesDbContext>();
        try
        {
            if (!await Acquire(database, pairingId, mode, cancellationToken))
                return new PairingAbandonmentBusy();
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            return await mediator.Send(new AbandonPairingCommand(pairingId, policy), cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception) when (IsPairingConflict(exception))
        {
            // A competing transition committed; the compensator rereads the committed state.
            return new PairingAbandonmentConflict();
        }
        catch (PostgresException exception) when (IsLockTimeout(exception))
        {
            // A locked transition did not resolve within the abandonment budget.
            return new PairingAbandonmentTimedOut();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException postgres && IsLockTimeout(postgres))
        {
            // EF wraps a lock timeout raised while saving the transition.
            return new PairingAbandonmentTimedOut();
        }
    }

    private async ValueTask<PairingRevocationRecordingResult> MarkRevoked(
        Guid pairingId,
        PairingLockMode mode,
        CancellationToken cancellationToken
    )
    {
        await using var scope = _scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<DevicesDbContext>();
        try
        {
            if (!await Acquire(database, pairingId, mode, cancellationToken))
                return new PairingRevocationRecordingBusy();
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            return await mediator.Send(new MarkPairingRevokedCommand(pairingId), cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception) when (IsPairingConflict(exception))
        {
            // Another writer changed the pairing before this marker was saved.
            return new PairingRevocationRecordingConflict();
        }
        catch (PostgresException exception) when (IsLockTimeout(exception))
        {
            // The marker can be retried after the current transition releases its lock.
            return new PairingRevocationRecordingBusy();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException postgres && IsLockTimeout(postgres))
        {
            // EF wraps a lock timeout raised while saving the marker.
            return new PairingRevocationRecordingBusy();
        }
    }

    private static async Task<bool> Acquire(
        DevicesDbContext database,
        Guid pairingId,
        PairingLockMode mode,
        CancellationToken cancellationToken
    )
    {
        await database.Database.BeginTransactionAsync(cancellationToken);
        await database.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '5s'", cancellationToken);
        var key = $"pairing-compensation:{pairingId:D}";
        if (mode is PairingLockMode.Wait)
        {
            await database.AcquireTransactionLock(key, cancellationToken);
            return true;
        }

        var acquired = await database
            .Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtextextended({key}, 0)) AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (!acquired)
            return false;
        var rows = await database
            .Database.SqlQuery<Guid>(
                $"SELECT id AS \"Value\" FROM devices.pairings WHERE id = {pairingId} FOR UPDATE SKIP LOCKED"
            )
            .ToListAsync(cancellationToken);
        return rows.Count == 1;
    }

    private static bool IsPairingConflict(DbUpdateConcurrencyException exception) =>
        exception.Entries.Count > 0 && exception.Entries.All(entry => entry.Entity is PairingAggregate);

    private static bool IsLockTimeout(PostgresException exception) =>
        exception.SqlState == PostgresErrorCodes.LockNotAvailable;

    private enum PairingLockMode
    {
        Wait,
        Try,
    }
}
