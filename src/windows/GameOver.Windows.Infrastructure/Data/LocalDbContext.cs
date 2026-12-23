using GameOver.Windows.Infrastructure.Accounting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Windows.Infrastructure.Data;

// ADR-0030, decision 4.
internal sealed class LocalDbContext : DbContext
{
    public const string FileName = "gameover.db";

    public LocalDbContext(DbContextOptions<LocalDbContext> options)
        : base(options) { }

    public static void Configure(DbContextOptionsBuilder options, string databasePath) =>
        options
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString())
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new StoredDeviceCredentialConfiguration());
        modelBuilder.ApplyConfiguration(new ControlledAccountConfiguration());
        modelBuilder.ApplyConfiguration(new UsageIntervalConfiguration());
    }
}
