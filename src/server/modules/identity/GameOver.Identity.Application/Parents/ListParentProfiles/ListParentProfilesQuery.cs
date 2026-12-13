using GameOver.Identity.Contracts.Parents;
using Mediator;

namespace GameOver.Identity.Application.Parents.ListParentProfiles;

public sealed record ListParentProfilesQuery(IReadOnlyCollection<Guid> ParentIds)
    : IQuery<IReadOnlyList<ParentProfileModel>>;
