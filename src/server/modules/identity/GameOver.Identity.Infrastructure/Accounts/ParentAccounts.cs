using GameOver.Identity.Application.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Identity.Infrastructure.Accounts;

internal sealed class ParentAccounts : IParentAccounts
{
    private readonly UserManager<ParentUser> _users;
    private readonly IPasswordHasher<ParentUser> _hasher;

    public ParentAccounts(UserManager<ParentUser> users, IPasswordHasher<ParentUser> hasher)
    {
        _users = users;
        _hasher = hasher;
    }

    public async Task<ParentAccount?> Find(string normalizedEmail, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ToAccount(await _users.FindByEmailAsync(normalizedEmail));
    }

    public async Task<ParentAccount?> FindById(Guid id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Not tracked: callers may read an account before taking its lock, and a tracked copy would make the update in
        // Activate work on that earlier read instead of loading the row again under the lock.
        return ToAccount(
            await _users.Users.AsNoTracking().FirstOrDefaultAsync(user => user.Id == id, cancellationToken)
        );
    }

    public async Task<Guid> CreateUnverified(
        string normalizedEmail,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = new ParentUser
        {
            Email = normalizedEmail,
            UserName = normalizedEmail,
            EmailConfirmed = false,
            CreatedAt = createdAt,
        };
        var result = await _users.CreateAsync(user);
        return result.Succeeded ? user.Id : throw Failed("Creating a parent account", result);
    }

    public string HashPassword(string password) => _hasher.HashPassword(new ParentUser(), password);

    public async Task Activate(Guid userId, string passwordHash, string locale, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _users.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"Activating parent account {userId} failed: it does not exist.");
        user.PasswordHash = passwordHash;
        user.EmailConfirmed = true;
        user.Locale = locale;
        var result = await _users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded)
            throw Failed("Activating a parent account", result);
    }

    private static ParentAccount? ToAccount(ParentUser? user) =>
        user is null ? null : new ParentAccount(user.Id, user.Email!, user.EmailConfirmed, user.Locale);

    // Codes only: error descriptions quote the user name, which is the email.
    private static InvalidOperationException Failed(string operation, IdentityResult result) =>
        new($"{operation} failed: " + string.Join(", ", result.Errors.Select(error => error.Code)));
}
