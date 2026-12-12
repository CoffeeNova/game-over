using GameOver.Identity.Application.IdentityProvider;
using Mediator;

namespace GameOver.Identity.Application.Parents.CreateParent;

public sealed record CreateParentCommand(ProviderAccount Account, string? VerifiedEmail) : ICommand<CreateParentResult>
{
    public override string ToString() => nameof(CreateParentCommand);
}

public sealed record CreateParentResult(Guid ParentId, bool Created);
