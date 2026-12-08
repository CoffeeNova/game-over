using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Application.Accounts.Passwords;
using GameOver.Identity.Application.Verification;
using GameOver.Identity.Domain.Verification;
using Mediator;

namespace GameOver.Identity.Application.Registration.RegisterParent;

public sealed class RegisterParentHandler : ICommandHandler<RegisterParentCommand, RegisterParentResult>
{
    private readonly IParentAccounts _accounts;
    private readonly IAccountLock _accountLock;
    private readonly IEmailLimits _limits;
    private readonly IRepository<PendingRegistration> _pendingRegistrations;
    private readonly IRepository<SentEmail> _sentEmails;
    private readonly TimeProvider _timeProvider;

    public RegisterParentHandler(
        IParentAccounts accounts,
        IAccountLock accountLock,
        IEmailLimits limits,
        IRepository<PendingRegistration> pendingRegistrations,
        IRepository<SentEmail> sentEmails,
        TimeProvider timeProvider
    )
    {
        _accounts = accounts;
        _accountLock = accountLock;
        _limits = limits;
        _pendingRegistrations = pendingRegistrations;
        _sentEmails = sentEmails;
        _timeProvider = timeProvider;
    }

    public async ValueTask<RegisterParentResult> Handle(
        RegisterParentCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);
        var email = EmailNormalizer.Normalize(command.Email);
        var codes = PasswordPolicy.Check(command.Password, email);
        if (codes.Count > 0)
            return new PasswordRejectedError(codes);

        // Hashing is the slow part and needs no lock; every path below it hashes exactly once.
        var passwordHash = _accounts.HashPassword(command.Password);
        await _accountLock.Acquire(email, cancellationToken);
        await Register(new Attempt(email, passwordHash, command.Locale), cancellationToken);
        return new RegistrationAccepted();
    }

    // Over a limit nothing is stored and nothing is sent, so the stored rows stay bounded.
    private async Task Register(Attempt attempt, CancellationToken cancellationToken)
    {
        var account = await _accounts.Find(attempt.Email, cancellationToken);
        var now = _timeProvider.GetUtcNow();
        if (!await _limits.Allows(account?.Id, now, cancellationToken))
            return;

        if (account is { EmailConfirmed: true })
        {
            NotifyAccountExists(account, now);
            return;
        }

        var userId = account?.Id ?? await _accounts.CreateUnverified(attempt.Email, now, cancellationToken);
        StartPendingRegistration(userId, attempt, now);
    }

    private void StartPendingRegistration(Guid userId, Attempt attempt, DateTimeOffset now)
    {
        var token = VerificationToken.New();
        var locale = attempt.Locale.Tag;
        _pendingRegistrations.Add(PendingRegistration.Start(userId, attempt.PasswordHash, locale, token.Hash, now));
        _sentEmails.Add(SentEmail.Verification(userId, attempt.Email, locale, token, now));
    }

    private void NotifyAccountExists(ParentAccount account, DateTimeOffset now) =>
        _sentEmails.Add(SentEmail.AccountExists(account.Id, account.Email, account.Locale ?? Locale.Default.Tag, now));

    private sealed record Attempt(string Email, string PasswordHash, Locale Locale)
    {
        // The email and the password hash must not reach logs.
        public override string ToString() => nameof(Attempt);
    }
}
