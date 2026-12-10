using GameOver.Identity.Application.Parents;
using GameOver.Identity.Infrastructure.Accounts;
using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Identity.Infrastructure.Parents;

internal sealed class ParentLogins : IParentLogins
{
    private readonly IdentityDbContext _context;

    public ParentLogins(IdentityDbContext context)
    {
        _context = context;
    }

    public async Task Lock(ProviderAccount account, CancellationToken cancellationToken)
    {
        if (_context.Database.CurrentTransaction is null)
            await _context.Database.BeginTransactionAsync(cancellationToken);

        var key = $"external-login:{account.Issuer}|{account.Subject}";
        await _context.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
            cancellationToken
        );
    }

    public Task<Guid?> FindParentId(ProviderAccount account, CancellationToken cancellationToken) =>
        _context
            .UserLogins.AsNoTracking()
            .Where(login => login.LoginProvider == account.Issuer && login.ProviderKey == account.Subject)
            .Select(login => (Guid?)login.UserId)
            .FirstOrDefaultAsync(cancellationToken);

    public Guid Add(ProviderAccount account, DateTimeOffset createdAt)
    {
        var user = new ParentUser { EmailConfirmed = false, CreatedAt = createdAt };
        _context.Users.Add(user);
        _context.UserLogins.Add(
            new IdentityUserLogin<Guid>
            {
                LoginProvider = account.Issuer,
                ProviderKey = account.Subject,
                UserId = user.Id,
            }
        );
        return user.Id;
    }
}
