using GameOver.BuildingBlocks.Application.Callers;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

// The family-scope query filter reads FamilyScopeIds. EF Core caches one model per context type and parameterizes only
// members of the context instance, so the filter must go through this member to see the caller of each request.
public abstract class ModuleDbContext : DbContext
{
    private readonly ICallerContext _callerContext;

    protected ModuleDbContext(DbContextOptions options, ICallerContext callerContext)
        : base(options)
    {
        ArgumentNullException.ThrowIfNull(callerContext);
        _callerContext = callerContext;
    }

    internal IReadOnlyList<Guid> FamilyScopeIds => _callerContext.FamilyIds;
}
