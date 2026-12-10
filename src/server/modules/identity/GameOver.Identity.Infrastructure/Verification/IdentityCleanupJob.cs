using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Identity.Application.Verification;
using GameOver.Identity.Domain.Verification;
using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GameOver.Identity.Infrastructure.Verification;

// Plain deletes by age (ADR-0014 allows ExecuteDelete in infrastructure jobs). The unverified account is deleted by
// a statement that also checks for a valid link, so a confirm racing with this job either verifies the account
// or finds nothing. Accounts with external logins are retained. Deleting an account cascades to its pending registrations.
internal sealed class IdentityCleanupJob : ICleanupJob
{
    // Every try-lock stays held until the batch commits; a PostgreSQL server holds only a limited number of locks.
    private const int BatchSize = 500;

    private readonly IdentityDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<IdentityCleanupJob> _logger;

    public IdentityCleanupJob(IdentityDbContext context, TimeProvider timeProvider, ILogger<IdentityCleanupJob> logger)
    {
        _context = context;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public string Name => IdentityDbContext.Schema;

    public async Task Run(CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var accounts = await DeleteUnverifiedAccounts(now, cancellationToken);
        var pendingRegistrations = await DeleteExpiredPendingRegistrations(now, cancellationToken);
        var sentEmails = await DeleteOldSendLog(now, cancellationToken);
        _logger.LogInformation(
            "Cleanup {JobName} deleted {Accounts} accounts, {PendingRegistrations} pending registrations, {SentEmails} send-log rows.",
            Name,
            accounts,
            pendingRegistrations,
            sentEmails
        );
    }

    private async Task<int> DeleteUnverifiedAccounts(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var total = 0;
        int deleted;
        do
        {
            deleted = await DeleteBatchOfUnverifiedAccounts(now, cancellationToken);
            total += deleted;
        } while (deleted == BatchSize);

        return total;
    }

    // A registration or confirm holds the advisory lock of its email until its transaction commits (AdvisoryAccountLock,
    // same key expression), and it must never see its account deleted meanwhile: the pending_registrations foreign key
    // would fail or the link it just sent would be dead. So the first statement try-locks each candidate and skips
    // accounts whose lock is held. The candidates are picked in a MATERIALIZED CTE and locked outside it, so no query
    // plan can try-lock rows that fail the filters; at most one batch of locks is held, which keeps the transaction
    // within the server's lock table. A batch with skipped accounts ends the loop; they are retried on the next run.
    // The locks stay until the commit, so the second statement decides with a snapshot taken after them: a
    // registration that committed after the first statement began shows its new link, and the account is kept.
    private async Task<int> DeleteBatchOfUnverifiedAccounts(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var createdBefore = now - AccountLifetime.Unverified;
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var locked = await _context
            .Database.SqlQuery<Guid>(
                $"""
                WITH candidates AS MATERIALIZED (
                    SELECT u.id, u.email FROM identity.users AS u
                    WHERE NOT u.email_confirmed AND u.created_at < {createdBefore}
                      AND NOT EXISTS (
                          SELECT 1 FROM identity.pending_registrations AS p WHERE p.user_id = u.id AND p.expires_at > {now})
                      AND NOT EXISTS (SELECT 1 FROM identity.user_logins AS l WHERE l.user_id = u.id)
                    LIMIT {BatchSize})
                SELECT c.id AS "Value" FROM candidates AS c
                WHERE pg_try_advisory_xact_lock(hashtextextended(c.email, 0))
                """
            )
            .ToArrayAsync(cancellationToken);
        var deleted = await _context.Database.ExecuteSqlAsync(
            $"""
            DELETE FROM identity.users AS u
            WHERE u.id = ANY({locked}) AND NOT u.email_confirmed AND u.created_at < {createdBefore}
              AND NOT EXISTS (
                  SELECT 1 FROM identity.pending_registrations AS p WHERE p.user_id = u.id AND p.expires_at > {now})
              AND NOT EXISTS (SELECT 1 FROM identity.user_logins AS l WHERE l.user_id = u.id)
            """,
            cancellationToken
        );
        await transaction.CommitAsync(cancellationToken);
        return deleted;
    }

    private Task<int> DeleteExpiredPendingRegistrations(DateTimeOffset now, CancellationToken cancellationToken) =>
        _context
            .Set<PendingRegistration>()
            .Where(registration => registration.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);

    private Task<int> DeleteOldSendLog(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sentBefore = now - AccountLifetime.SendLog;
        return _context.Set<SentEmail>().Where(sent => sent.SentAt < sentBefore).ExecuteDeleteAsync(cancellationToken);
    }
}
