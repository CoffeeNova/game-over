using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

public static class FamilyScope
{
    internal const string FilterName = "FamilyScope";

    extension<T>(DbSet<T> set)
        where T : class, IFamilyOwned
    {
        // Names the filter so every other filter stays (ADR-0014).
        public IQueryable<T> AcrossFamilies() => set.IgnoreQueryFilters([FilterName]);
    }
}
