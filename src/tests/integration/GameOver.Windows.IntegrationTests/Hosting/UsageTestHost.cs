using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Application.Time;
using GameOver.Windows.Domain.Accounting;
using GameOver.Windows.Infrastructure.Data;
using GameOver.Windows.IntegrationTests.Support;
using GameOver.Windows.Service.Bootstrap;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using static GameOver.Windows.IntegrationTests.Support.TestSids;

namespace GameOver.Windows.IntegrationTests.Hosting;

// The service host over a real local database, with fake Windows sessions and clocks. The child is signed in at the
// console, unlocked, and controlled.
internal sealed class UsageTestHost : IAsyncDisposable
{
    private readonly ServiceHostFolders _folders;
    private readonly IWindowsSessions _windows = Substitute.For<IWindowsSessions>();
    private readonly IUnbiasedClock _clock = Substitute.For<IUnbiasedClock>();
    private readonly FakeTimeProvider _time = new();
    private readonly SaveProbe _saves = new();
    private readonly LocalDatabase _database;
    private readonly IHost _host;
    private TimeSpan _elapsed = TimeSpan.FromHours(1);

    private const int SessionId = 1;

    // Closing leftovers at start, then the first step.
    private const int SavesAtStart = 2;

    private UsageTestHost(ServiceHostFolders folders, LocalDatabase database)
    {
        _folders = folders;
        _database = database;
        _clock.Elapsed.Returns(_ => _elapsed);
        _windows.ReadSessionIds().Returns(new SessionIds([SessionId]));
        _windows.ReadActiveConsoleId().Returns(SessionId);
        _windows.ReadUser(SessionId).Returns(new SignedInUser(SidA));
        _windows.ReadLockState(SessionId).Returns(SessionLockState.Unlocked);
        _host = BuildHost();
    }

    public int UnitsOfWork => _saves.Units;

    public bool IsStopping =>
        _host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested;

    public IReadOnlyList<FakeLogRecord> Logs => _host.Services.GetFakeLogCollector().GetSnapshot();

    public static async Task<UsageTestHost> Create(CancellationToken cancellationToken)
    {
        var folders = new ServiceHostFolders();
        var database = await LocalDatabase.Migrate(folders.Paths.DataRoot, cancellationToken);
        var host = new UsageTestHost(folders, database);
        await host.Store(new ControlledAccount(SidA), cancellationToken);
        return host;
    }

    public async Task Start(CancellationToken cancellationToken)
    {
        await _host.StartAsync(cancellationToken);
        await _saves.WaitForSaves(SavesAtStart, cancellationToken);
    }

    public Task Stop(CancellationToken cancellationToken) => _host.StopAsync(cancellationToken);

    // A step after a failed one saves twice when closing works: the closed intervals, then the new reading.
    public async Task Step(CancellationToken cancellationToken, int saves = 1)
    {
        _elapsed += TimeSpan.FromSeconds(5);
        _time.Advance(TimeSpan.FromSeconds(5));
        await _saves.WaitForSaves(saves, cancellationToken);
    }

    // The timer can fire during the advance, so only use it while no step saves.
    public void Advance(TimeSpan by) => _time.Advance(by);

    public async Task Lock(CancellationToken cancellationToken)
    {
        _windows.ReadLockState(SessionId).Returns(SessionLockState.Locked);
        _host.Services.GetRequiredService<ISessionTracker>().Refresh();
        await _saves.WaitForSaves(1, cancellationToken);
    }

    // The error text contains a SID, as a message of the database can.
    public async Task RefuseWrites(CancellationToken cancellationToken)
    {
        await _database.Execute(Refuse("INSERT"), cancellationToken);
        await _database.Execute(Refuse("UPDATE"), cancellationToken);
    }

    public async Task AllowWrites(CancellationToken cancellationToken)
    {
        await _database.Execute("DROP TRIGGER refuse_INSERT", cancellationToken);
        await _database.Execute("DROP TRIGGER refuse_UPDATE", cancellationToken);
    }

    public Task RefuseReads(CancellationToken cancellationToken) =>
        _database.Execute("ALTER TABLE controlled_accounts RENAME TO refused_accounts", cancellationToken);

    public Task AllowReads(CancellationToken cancellationToken) =>
        _database.Execute("ALTER TABLE refused_accounts RENAME TO controlled_accounts", cancellationToken);

    public Task Store(object aggregate, CancellationToken cancellationToken) =>
        _database.Store([aggregate], cancellationToken);

    public Task<IReadOnlyList<UsageInterval>> Intervals(CancellationToken cancellationToken) =>
        _database.Intervals(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        _host.Dispose();
        await _database.DisposeAsync();
        _saves.Dispose();
        _folders.Dispose();
    }

    private static string Refuse(string operation) => $"""
        CREATE TRIGGER refuse_{operation} BEFORE {operation} ON usage_intervals
        BEGIN SELECT RAISE(ABORT, 'refused for {SidA}'); END
        """;

    private IHost BuildHost()
    {
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);
        builder.Logging.AddFakeLogging();
        builder.Services.AddSingleton<TimeProvider>(_time);
        builder.Services.AddSingleton(_clock);
        builder.Services.AddSingleton(_windows);
        builder.Services.AddScoped(provider =>
            _saves.Wrap(new UnitOfWork<LocalDbContext>(provider.GetRequiredService<LocalDbContext>()))
        );
        return builder.Build();
    }
}
