using Microsoft.EntityFrameworkCore;

#pragma warning disable CA1050 // The global namespace is the point of this fixture.
public sealed class GlobalNamespaceIgnoringService
{
    public static IQueryable<string> Run(IQueryable<string> query) => query.IgnoreQueryFilters();
}
#pragma warning restore CA1050
