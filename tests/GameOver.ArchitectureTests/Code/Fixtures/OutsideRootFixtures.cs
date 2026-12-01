using Microsoft.EntityFrameworkCore;

namespace GameOver.ArchitectureTests.OutsideRootFixtures;

public sealed class OutsideRootIgnoringService
{
    public static IQueryable<string> Run(IQueryable<string> query) => query.IgnoreQueryFilters();
}
