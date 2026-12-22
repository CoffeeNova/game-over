using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GameOver.Windows.Infrastructure.Data;

// Used only by the EF Core tools to generate migrations.
internal sealed class LocalDbContextDesignFactory : IDesignTimeDbContextFactory<LocalDbContext>
{
    public LocalDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<LocalDbContext>();
        LocalDbContext.Configure(builder, Path.Combine(Path.GetTempPath(), "gameover-design.db"));
        return new LocalDbContext(builder.Options);
    }
}
