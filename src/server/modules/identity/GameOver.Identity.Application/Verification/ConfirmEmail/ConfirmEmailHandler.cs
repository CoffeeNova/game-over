using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Application.Verification.Specifications;
using GameOver.Identity.Domain.Verification;
using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.Identity.Application.Verification.ConfirmEmail;

public sealed class ConfirmEmailHandler : ICommandHandler<ConfirmEmailCommand, ConfirmEmailResult>
{
    private readonly IReadRepository<PendingRegistration> _pendingRead;
    private readonly IRepository<PendingRegistration> _pending;
    private readonly IParentAccounts _accounts;
    private readonly IAccountLock _accountLock;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ConfirmEmailHandler> _logger;

    public ConfirmEmailHandler(
        IReadRepository<PendingRegistration> pendingRead,
        IRepository<PendingRegistration> pending,
        IParentAccounts accounts,
        IAccountLock accountLock,
        TimeProvider timeProvider,
        ILogger<ConfirmEmailHandler> logger
    )
    {
        _pendingRead = pendingRead;
        _pending = pending;
        _accounts = accounts;
        _accountLock = accountLock;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async ValueTask<ConfirmEmailResult> Handle(ConfirmEmailCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = await Confirm(command.Token.Trim(), cancellationToken);
        if (result is VerificationLinkInvalidError invalid)
            _logger.LogInformation("Verification link rejected: {Problem}.", invalid.Problem);

        return result;
    }

    private async Task<ConfirmEmailResult> Confirm(string token, CancellationToken cancellationToken)
    {
        if (token.Length == 0)
            return new VerificationLinkInvalidError(VerificationLinkProblem.MissingToken);

        var tokenHash = VerificationToken.HashOf(token);
        var found = await FindAccountToConfirm(tokenHash, cancellationToken);
        return found switch
        {
            ParentAccount account => await ConfirmUnderLock(account, tokenHash, cancellationToken),
            VerificationLinkInvalidError invalid => invalid,
            null => throw new UnreachableException(),
        };
    }

    private async Task<AccountToConfirmResult> FindAccountToConfirm(
        string tokenHash,
        CancellationToken cancellationToken
    )
    {
        var byTokenHash = new PendingRegistrationByTokenHash(tokenHash);
        var registration = await _pendingRead.FirstOrDefault(byTokenHash, cancellationToken);
        if (registration is null)
            return new VerificationLinkInvalidError(VerificationLinkProblem.UnknownToken);

        if (!registration.IsValidAt(_timeProvider.GetUtcNow()))
            return new VerificationLinkInvalidError(VerificationLinkProblem.Expired);

        return await CheckAccount(registration.UserId, cancellationToken);
    }

    private async Task<AccountToConfirmResult> CheckAccount(Guid userId, CancellationToken cancellationToken)
    {
        var account = await _accounts.FindById(userId, cancellationToken);
        if (account is null)
            return new VerificationLinkInvalidError(VerificationLinkProblem.AccountNotFound);

        if (account.EmailConfirmed)
            return new VerificationLinkInvalidError(VerificationLinkProblem.AlreadyVerified);

        return account;
    }

    private async Task<ConfirmEmailResult> ConfirmUnderLock(
        ParentAccount account,
        string tokenHash,
        CancellationToken cancellationToken
    )
    {
        // The checks before need no lock and turn away most bad links cheaply. Whatever decides the outcome is read
        // again below, under the lock that registration takes too, so concurrent confirms and registrations of one
        // email run one after another. The already-confirmed check is not repeated: every confirm deletes all pending
        // registrations of the account in the same transaction, so after a concurrent confirm this re-read finds
        // nothing. Any future flow that verifies an account (E02-F04) must delete its pending registrations too.
        await _accountLock.Acquire(account.Email, cancellationToken);
        var registration = await _pending.FirstOrDefault(
            new PendingRegistrationByTokenHash(tokenHash),
            cancellationToken
        );
        if (registration is null)
            return new VerificationLinkInvalidError(VerificationLinkProblem.UnknownToken);

        if (!registration.IsValidAt(_timeProvider.GetUtcNow()))
            return new VerificationLinkInvalidError(VerificationLinkProblem.Expired);

        return await Activate(registration, cancellationToken);
    }

    private async Task<EmailConfirmed> Activate(PendingRegistration registration, CancellationToken cancellationToken)
    {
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
