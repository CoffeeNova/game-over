using GameOver.Windows.Infrastructure.Accounting;
using GameOver.Windows.Infrastructure.Time;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Infrastructure.Data;

// ADR-0030, decision 4.
internal sealed class LocalDbContext : DbContext
{
    // EF Core logs these with the exception, whose message can contain a SID, and at every retry. The caller gets the
    // same exception and reports it.
    private static readonly EventId[] _failureEvents =
    [
        CoreEventId.SaveChangesFailed,
        CoreEventId.QueryIterationFailed,
        RelationalEventId.CommandError,
        RelationalEventId.ConnectionError,
        RelationalEventId.TransactionError,
    ];

    public const string FileName = "gameover.db";

    public LocalDbContext(DbContextOptions<LocalDbContext> options)
        : base(options) { }

    public static void Configure(DbContextOptionsBuilder options, string databasePath) =>
        options
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString())
            .UseSnakeCaseNamingConvention()
            .ConfigureWarnings(warnings => warnings.Ignore(_failureEvents));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new StoredDeviceCredentialConfiguration());
        modelBuilder.ApplyConfiguration(new ControlledAccountConfiguration());
        modelBuilder.ApplyConfiguration(new UsageIntervalConfiguration());
        modelBuilder.ApplyConfiguration(new ClockStateConfiguration());
    }
}
