using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Domain.Children;
using Mediator;

namespace GameOver.Families.Application.Children.GetChild;

public sealed class GetChildHandler : IQueryHandler<GetChildQuery, GetChildResult>
{
    private readonly IReadRepository<ChildProfile> _children;

    public GetChildHandler(IReadRepository<ChildProfile> children)
    {
        _children = children;
    }

    public async ValueTask<GetChildResult> Handle(GetChildQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var child = await _children.FirstOrDefault(new ChildOfFamily(query.FamilyId, query.ChildId), cancellationToken);
        if (child is null)
            return new NotFoundError();

        return ChildProfileMapper.ToModel(child);
    }
}
