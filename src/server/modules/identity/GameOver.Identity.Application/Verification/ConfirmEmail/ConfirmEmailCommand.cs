using Mediator;

namespace GameOver.Identity.Application.Verification.ConfirmEmail;

public sealed record ConfirmEmailCommand(string Token) : ICommand<ConfirmEmailResult>
{
    // The token is the secret that opens the link: it must not reach logs.
    public override string ToString() => nameof(ConfirmEmailCommand);
}
