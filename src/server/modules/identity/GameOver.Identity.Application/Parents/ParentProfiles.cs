using GameOver.Identity.Application.Parents.ListParentProfiles;
using GameOver.Identity.Contracts.Parents;
using Mediator;

namespace GameOver.Identity.Application.Parents;

internal sealed class ParentProfiles : IParentProfiles
{
    private readonly ISender _sender;

    public ParentProfiles(ISender sender)
    {
        _sender = sender;
    }

    public async Task<IReadOnlyList<ParentProfileModel>> List(
        IReadOnlyCollection<Guid> parentIds,
        CancellationToken cancellationToken
    ) => await _sender.Send(new ListParentProfilesQuery(parentIds), cancellationToken);
}
