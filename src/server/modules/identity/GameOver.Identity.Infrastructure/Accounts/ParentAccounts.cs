using GameOver.Identity.Application.Accounts;
using Microsoft.AspNetCore.Identity;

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

    public async Task<bool> Exists(string normalizedEmail, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _users.FindByEmailAsync(normalizedEmail) is not null;
    }

    public async Task Create(string normalizedEmail, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = new ParentUser
        {
            Email = normalizedEmail,
            UserName = normalizedEmail,
            EmailConfirmed = false,
        };
        var result = await _users.CreateAsync(user, password);
        if (!result.Succeeded)
            throw CreationFailed(result);
    }

    public void HashAndDiscard(string password) => _hasher.HashPassword(new ParentUser(), password);

    // Codes only: error descriptions quote the user name, which is the email.
    private static InvalidOperationException CreationFailed(IdentityResult result) =>
        new("Creating a parent account failed: " + string.Join(", ", result.Errors.Select(error => error.Code)));
}
