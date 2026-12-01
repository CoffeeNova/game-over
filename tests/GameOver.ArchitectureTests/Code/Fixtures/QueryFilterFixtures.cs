using Ardalis.Specification;
using Microsoft.EntityFrameworkCore;

namespace GameOver.ArchitectureTests.QueryFilterFixtures.Specs;

public sealed class IgnoringSpecification : Specification<string>
{
    public IgnoringSpecification()
    {
        Query.IgnoreQueryFilters();
    }
}

public sealed class CleanSpecification : Specification<string>
{
    public CleanSpecification()
    {
        Query.Where(value => value.Length > 0);
    }
}

public sealed class IgnoringQueryService
{
    public static IQueryable<string> Run(IQueryable<string> query) => query.IgnoreQueryFilters();
}

public sealed class NamedIgnoringQueryService
{
    public static IQueryable<string> Run(IQueryable<string> query) => query.IgnoreQueryFilters(["tenant"]);
}

public sealed class CleanQueryService
{
    public static IQueryable<string> Run(IQueryable<string> query) => query.Take(1);
}
