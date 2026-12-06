using Microsoft.AspNetCore.Identity;

namespace GameOver.Identity.Infrastructure.Accounts;

internal sealed class ParentUser : IdentityUser<Guid>
{
    public ParentUser() => Id = Guid.CreateVersion7();

    // IdentityUser returns UserName, which is the email: it must not reach logs.
    public override string ToString() => $"{nameof(ParentUser)} {Id}";
}
