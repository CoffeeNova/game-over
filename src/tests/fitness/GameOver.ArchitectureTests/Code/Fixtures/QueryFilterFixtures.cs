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

// The call sits in a compiler-generated state machine type nested in this one.
public sealed class AsyncIgnoringQueryService
{
    public static async Task<int> Run(IQueryable<string> query)
    {
        await Task.Yield();
        return query.IgnoreQueryFilters().Count();
    }
}

// The call sits in a compiler-generated closure type nested in this one.
public sealed class LambdaIgnoringQueryService
{
    public static Func<IQueryable<string>, IQueryable<string>> Build() => query => query.IgnoreQueryFilters();
}

// The call sits in a hand-written nested type; the rule reports the outermost type.
public sealed class NestedIgnoringHolder
{
    public sealed class Inner
    {
        public static IQueryable<string> Run(IQueryable<string> query) => query.IgnoreQueryFilters();
    }
}

// Same simple name as the real opt-out, but another full name: the exemption does not apply.
public static class FamilyScope
{
    public static IQueryable<string> AcrossFamilies(IQueryable<string> query) => query.IgnoreQueryFilters();
}

public sealed class CleanQueryService
{
    public static IQueryable<string> Run(IQueryable<string> query) => query.Take(1);
}
