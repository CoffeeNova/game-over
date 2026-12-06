using Mediator;

namespace GameOver.Identity.Application.Registration.RegisterParent;

public sealed record RegisterParentCommand(string Email, string Password) : ICommand<RegisterParentResult>
{
    // The generated ToString would print the email and the password.
    public override string ToString() => nameof(RegisterParentCommand);
}
