using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

internal sealed class ModuleMigrator<TContext> : IModuleMigrator
    where TContext : DbContext
{
    private readonly TContext _context;

    public ModuleMigrator(TContext context, string schema)
    {
        _context = context;
        Schema = schema;
    }

    public string Schema { get; }

    public Task Migrate(CancellationToken cancellationToken) => _context.Database.MigrateAsync(cancellationToken);
}
