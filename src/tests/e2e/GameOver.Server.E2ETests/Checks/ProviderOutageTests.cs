using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Checks;

public sealed class ProviderOutageCheckTests
{
    [Test]
    public async Task DisposeAsync_StartsProvider_WhenTestTokenIsCancelled()
    {
        // Arrange
        using var test = new CancellationTokenSource();
        List<bool> startsCancelled = [];
        var outage = await ProviderOutage.Begin(_ => Task.CompletedTask, Start(startsCancelled), test.Token);
        await test.CancelAsync();

        // Act
        await outage.DisposeAsync();

        // Assert
        startsCancelled.ShouldBe([false]);
    }

    [Test]
    public async Task Begin_StartsProvider_WhenStopFails()
    {
        // Arrange
        List<bool> startsCancelled = [];
        var failure = new InvalidOperationException("stop failed");

        // Act
        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            ProviderOutage.Begin(_ => Task.FromException(failure), Start(startsCancelled), CancellationToken.None)
        );

        // Assert
        error.ShouldBeSameAs(failure);
        startsCancelled.ShouldBe([false]);
    }

    [Test]
    public async Task DisposeAsync_StartsProviderOnce_WhenOutageEnded()
    {
        // Arrange
        List<bool> startsCancelled = [];
        var outage = await ProviderOutage.Begin(
            _ => Task.CompletedTask,
            Start(startsCancelled),
            CancellationToken.None
        );
        await outage.End();

        // Act
        await outage.DisposeAsync();

        // Assert
        startsCancelled.Count.ShouldBe(1);
    }

    // Records for each start whether its token was already cancelled.
    private static Func<CancellationToken, Task> Start(List<bool> startsCancelled) =>
        token =>
        {
            startsCancelled.Add(token.IsCancellationRequested);
            return Task.CompletedTask;
        };
}
