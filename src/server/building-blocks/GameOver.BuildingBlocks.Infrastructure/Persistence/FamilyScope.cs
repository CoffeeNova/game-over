using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

public static class FamilyScope
{
    public const string FilterName = "FamilyScope";

    extension<T>(DbSet<T> set)
        where T : class, IFamilyOwned
    {
        // The only IgnoreQueryFilters call in server code. It skips the family scope and keeps every other filter.
        public IQueryable<T> AcrossFamilies() => set.IgnoreQueryFilters([FilterName]);
    }
}
