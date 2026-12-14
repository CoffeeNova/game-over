using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Families.Application.Callers;
using GameOver.Families.Application.Families.Models;
using GameOver.Families.Domain.Families;
using Mediator;

namespace GameOver.Families.Application.Families.ListFamilies;

public sealed class ListFamiliesHandler : IQueryHandler<ListFamiliesQuery, IReadOnlyList<FamilySummaryModel>>
{
    private readonly IReadRepository<Family> _families;
    private readonly ICallerContext _caller;

    public ListFamiliesHandler(IReadRepository<Family> families, ICallerContext caller)
    {
        _families = families;
        _caller = caller;
    }

    public async ValueTask<IReadOnlyList<FamilySummaryModel>> Handle(
        ListFamiliesQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        return await _families.List(new FamilySummariesOfParent(_caller.RequiredParentId), cancellationToken);
    }
}
