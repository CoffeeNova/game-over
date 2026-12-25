using System.Diagnostics;
using GameOver.Windows.Application.Accounting;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Application.Sessions;

namespace GameOver.Windows.Service.Hosting;

internal sealed class UsageMonitor : BackgroundService
{
    private static readonly TimeSpan _period = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _warningInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILocalDatabaseGuard _database;
    private readonly ISessionTracker _tracker;
    private readonly TimeProvider _time;
    private readonly ILogger<UsageMonitor> _logger;
    private readonly PeriodicTimer _timer;
    private readonly SemaphoreSlim _gate = new(1);
    private readonly Dictionary<LocalDatabaseError, long> _reportedErrors = [];
    private bool _closeFirst;
    private bool _started;

    // The timer is created here: ExecuteAsync runs on another thread, after StartAsync has returned.
    public UsageMonitor(
        IServiceScopeFactory scopes,
        ILocalDatabaseGuard database,
        ISessionTracker tracker,
        TimeProvider time,
        ILogger<UsageMonitor> logger
    )
    {
        _scopes = scopes;
        _database = database;
        _tracker = tracker;
        _time = time;
        _logger = logger;
        _timer = new PeriodicTimer(_period, time);
    }

    // Intervals are open here only when the service did not stop cleanly.
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await Recover(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await CloseOpen(cancellationToken);
    }

    public override void Dispose()
    {
        _timer.Dispose();
        _gate.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RunSteps(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping. StopAsync closes the open intervals.
        }
    }

    // When one loop fails, the other one is stopped, so that the failure ends the host.
    private async Task RunSteps(CancellationToken stoppingToken)
    {
        using var loops = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var ticks = StepOnTicks(loops.Token);
        var changes = StepOnChanges(loops.Token);
        await Task.WhenAny(ticks, changes);
        await loops.CancelAsync();
        await Task.WhenAll(ticks, changes);
    }

    private async Task StepOnTicks(CancellationToken cancellationToken)
    {
        while (await _timer.WaitForNextTickAsync(cancellationToken))
            await Step(cancellationToken);
    }

    private async Task StepOnChanges(CancellationToken cancellationToken)
    {
        await foreach (var _ in _tracker.Watch(cancellationToken))
            await Step(cancellationToken);
    }

    private async Task Step(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_closeFirst)
                await Recover(cancellationToken);

            if (!_closeFirst)
                await Save((recorder, token) => recorder.Record(token), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    // A failed start is repeated as a whole: closing alone would leave the clock without its stored state.
    private Task Recover(CancellationToken cancellationToken) =>
        _started ? CloseOpen(cancellationToken) : Save((recorder, token) => recorder.Start(token), cancellationToken);

    private Task CloseOpen(CancellationToken cancellationToken) =>
        Save((recorder, token) => recorder.CloseOpen(token), cancellationToken);

    private async Task Save(
        Func<IUsageRecorder, CancellationToken, Task> operation,
        CancellationToken cancellationToken
    )
    {
        var result = await _database.Run(token => RunInScope(operation, token), cancellationToken);
        Action report = result switch
        {
            ChangesSaved saved => () => ReportSaved(saved),
            LocalDatabaseError error => () => ReportFailure(error),
            null => throw new UnreachableException(),
        };
        report();
    }

    private async Task<int> RunInScope(
        Func<IUsageRecorder, CancellationToken, Task> operation,
        CancellationToken cancellationToken
    )
    {
        await using var scope = _scopes.CreateAsyncScope();
        await operation(scope.ServiceProvider.GetRequiredService<IUsageRecorder>(), cancellationToken);
        return await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChanges(cancellationToken);
    }

    // An operation without changes writes nothing, so it does not show that saving works.
    private void ReportSaved(ChangesSaved saved)
    {
        _started = true;
        _closeFirst = false;
        if (_reportedErrors.Count == 0 || saved.Rows == 0)
            return;

        _reportedErrors.Clear();
        _logger.LogInformation("Saving screen time works again.");
    }

    // Each error once an hour until a write succeeds: a full disk can give several codes in turn.
    private void ReportFailure(LocalDatabaseError error)
    {
        _closeFirst = true;
        if (_reportedErrors.TryGetValue(error, out var reported) && _time.GetElapsedTime(reported) < _warningInterval)
            return;

        _reportedErrors[error] = _time.GetTimestamp();

        _logger.LogWarning(
            "Saving screen time failed with SQLite error {SqliteErrorCode}. No time is counted until saving works.",
            error.SqliteErrorCode
        );
    }
}
