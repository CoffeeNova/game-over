using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Windows.Infrastructure.Data;

// The Windows client does not reference server building blocks, so this is a plain DbContext. One context per
// operation, never one for the life of the process.
internal sealed class LocalDbContext : DbContext
{
    public const string FileName = "gameover.db";

    public LocalDbContext(DbContextOptions<LocalDbContext> options)
        : base(options) { }

    public DbSet<DeviceCredentialRecord> DeviceCredentials => Set<DeviceCredentialRecord>();

    // The path is built from the data root in code, never from configuration.
    public static void Configure(DbContextOptionsBuilder options, string databasePath) =>
        options
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString())
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<DeviceCredentialRecord>().Property(record => record.Id).ValueGeneratedNever();
}
