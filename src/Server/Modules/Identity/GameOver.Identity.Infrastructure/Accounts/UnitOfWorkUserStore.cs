using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace GameOver.Identity.Infrastructure.Accounts;

// The stock store saves on every call, which would commit outside the module's unit of work.
internal sealed class UnitOfWorkUserStore
    : Microsoft.AspNetCore.Identity.EntityFrameworkCore.UserOnlyStore<ParentUser, IdentityDbContext, Guid>
{
    public UnitOfWorkUserStore(IdentityDbContext context, IdentityErrorDescriber describer)
        : base(context, describer) => AutoSaveChanges = false;
}
