using GameOver.Identity.Application.Accounts.Passwords;
using Microsoft.AspNetCore.Identity;

namespace GameOver.Identity.Infrastructure.Accounts;

internal sealed class PolicyPasswordValidator : IPasswordValidator<ParentUser>
{
    public Task<IdentityResult> ValidateAsync(UserManager<ParentUser> manager, ParentUser user, string? password)
    {
        var codes = PasswordPolicy.Check(password ?? string.Empty, user.Email ?? string.Empty);
        return Task.FromResult(ToResult(codes));
    }

    private static IdentityResult ToResult(IReadOnlyList<string> codes) =>
        codes.Count == 0
            ? IdentityResult.Success
            : IdentityResult.Failed([.. codes.Select(code => new IdentityError { Code = code })]);
}
