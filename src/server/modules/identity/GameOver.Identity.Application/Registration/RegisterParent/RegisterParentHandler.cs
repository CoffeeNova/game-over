using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Application.Accounts.Passwords;
using Mediator;

namespace GameOver.Identity.Application.Registration.RegisterParent;

public sealed class RegisterParentHandler : ICommandHandler<RegisterParentCommand, RegisterParentResult>
{
    private readonly IParentAccounts _accounts;

    public RegisterParentHandler(IParentAccounts accounts)
    {
        _accounts = accounts;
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

        await CreateUnlessExists(email, command.Password, cancellationToken);
        return new RegistrationAccepted();
    }

    private async Task CreateUnlessExists(string email, string password, CancellationToken cancellationToken)
    {
        if (await _accounts.Exists(email, cancellationToken))
        {
            _accounts.HashAndDiscard(password);
            return;
        }

        await _accounts.Create(email, password, cancellationToken);
    }
}
