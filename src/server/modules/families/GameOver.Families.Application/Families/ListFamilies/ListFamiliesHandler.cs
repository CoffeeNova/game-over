using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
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
        if (_caller.Caller is not ParentCaller parent)
            throw new InvalidOperationException("Listing families needs a parent caller.");

        return await _families.List(new FamilySummariesOfParent(parent.ParentId), cancellationToken);
    }
}
