using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Application.Verification.Specifications;
using GameOver.Identity.Domain.Verification;
using Mediator;

namespace GameOver.Identity.Application.Verification.ConfirmEmail;

public sealed class ConfirmEmailHandler : ICommandHandler<ConfirmEmailCommand, ConfirmEmailResult>
{
    private readonly IReadRepository<PendingRegistration> _pendingRead;
    private readonly IRepository<PendingRegistration> _pending;
    private readonly IParentAccounts _accounts;
    private readonly IAccountLock _accountLock;
    private readonly TimeProvider _timeProvider;

    public ConfirmEmailHandler(
        IReadRepository<PendingRegistration> pendingRead,
        IRepository<PendingRegistration> pending,
        IParentAccounts accounts,
        IAccountLock accountLock,
        TimeProvider timeProvider
    )
    {
        _pendingRead = pendingRead;
        _pending = pending;
        _accounts = accounts;
        _accountLock = accountLock;
        _timeProvider = timeProvider;
    }

    public async ValueTask<ConfirmEmailResult> Handle(ConfirmEmailCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var token = command.Token.Trim();
        if (token.Length == 0)
            return new VerificationLinkInvalidError();

        var tokenHash = VerificationToken.HashOf(token);
        var account = await FindAccountToConfirm(tokenHash, cancellationToken);
        if (account is null)
            return new VerificationLinkInvalidError();

        // The checks above need no lock and turn away most bad links cheaply. Whatever decides the outcome is read
        // again below, under the lock that registration takes too, so concurrent confirms and registrations of one
        // email run one after another.
        await _accountLock.Acquire(account.Email, cancellationToken);
        return await ConfirmUnderLock(tokenHash, cancellationToken);
    }

    private async Task<ParentAccount?> FindAccountToConfirm(string tokenHash, CancellationToken cancellationToken)
    {
        var registration = await _pendingRead.FirstOrDefault(
            new PendingRegistrationByTokenHash(tokenHash),
            cancellationToken
        );
        if (registration is null || !registration.IsValidAt(_timeProvider.GetUtcNow()))
            return null;

        var account = await _accounts.FindById(registration.UserId, cancellationToken);
        return account is { EmailConfirmed: false } ? account : null;
    }

    private async Task<ConfirmEmailResult> ConfirmUnderLock(string tokenHash, CancellationToken cancellationToken)
    {
        // The already-confirmed check is not repeated here: every confirm deletes all pending registrations of the
        // account in the same transaction, so after a concurrent confirm this re-read finds nothing. Any future flow
        // that verifies an account (E02-F04) must delete its pending registrations too.
        var registration = await _pending.FirstOrDefault(
            new PendingRegistrationByTokenHash(tokenHash),
            cancellationToken
        );
        if (registration is null || !registration.IsValidAt(_timeProvider.GetUtcNow()))
            return new VerificationLinkInvalidError();

        await _accounts.Activate(
            registration.UserId,
            registration.PasswordHash,
            registration.Locale,
            cancellationToken
        );
        var registrations = await _pending.List(new PendingRegistrationsOfUser(registration.UserId), cancellationToken);
        foreach (var pending in registrations)
            _pending.Remove(pending);

        return new EmailConfirmed();
    }
}
