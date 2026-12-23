namespace GameOver.Server.E2ETests.Scenarios;

internal static class Cleanup
{
    // One failed disposal must not leave the remaining browser contexts open.
    public static async Task DisposeAll(IEnumerable<IAsyncDisposable> items)
    {
        List<Exception> failures = [];
        foreach (var item in items)
        {
            try
            {
                await item.DisposeAsync();
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }
        if (failures.Count > 0)
            throw new AggregateException(failures);
    }
}
