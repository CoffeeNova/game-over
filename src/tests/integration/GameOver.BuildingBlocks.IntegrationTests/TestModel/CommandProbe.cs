using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

// Records the commands that EF executes and can hold the first command that matches a predicate until released, so a
// test can act between two commands of one save.
public sealed class CommandProbe : DbCommandInterceptor
{
    private readonly ConcurrentQueue<string> _commands = [];
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Func<string, bool>? _holdWhen;

    public IReadOnlyCollection<string> Commands => _commands;

    public Task Reached => _reached.Task;

    public void HoldWhen(Func<string, bool> predicate) => _holdWhen = predicate;

    public void Release() => _release.TrySetResult();

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default
    )
    {
        await Observe(command);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        await Observe(command);
        return result;
    }

    public override async ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default
    )
    {
        await Observe(command);
        return result;
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result
    )
    {
        _commands.Enqueue(command.CommandText);
        return result;
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result
    )
    {
        _commands.Enqueue(command.CommandText);
        return result;
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result
    )
    {
        _commands.Enqueue(command.CommandText);
        return result;
    }

    private async Task Observe(DbCommand command)
    {
        _commands.Enqueue(command.CommandText);
        if (_holdWhen?.Invoke(command.CommandText) != true || _reached.Task.IsCompleted)
            return;

        _reached.TrySetResult();
        await _release.Task;
    }
}
