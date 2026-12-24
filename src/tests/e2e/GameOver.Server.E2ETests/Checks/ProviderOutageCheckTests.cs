using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Checks;

public sealed class ProviderOutageCheckTests
{
    [Test]
    public async Task Begin_GivesStopOwnTimeLimit_WhenOutageBegins()
    {
        // Arrange
        CancellationToken stopToken = default;

        // Act
        await using var outage = await ProviderOutage.Begin(
            token =>
            {
                stopToken = token;
                return Task.CompletedTask;
            },
            _ => Task.CompletedTask
        );

        // Assert
        stopToken.CanBeCanceled.ShouldBeTrue();
    }

    [Test]
    public async Task DisposeAsync_StartsProvider_WhenOutageIsOpen()
    {
        // Arrange
        List<bool> startsCancelled = [];
        var outage = await ProviderOutage.Begin(_ => Task.CompletedTask, Start(startsCancelled));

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

        // Act and Assert
        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            ProviderOutage.Begin(_ => Task.FromException(failure), Start(startsCancelled))
        );
        error.ShouldBeSameAs(failure);
        startsCancelled.ShouldBe([false]);
    }

    [Test]
    public async Task DisposeAsync_StartsProviderOnce_WhenOutageEnded()
    {
        // Arrange
        List<bool> startsCancelled = [];
        var outage = await ProviderOutage.Begin(_ => Task.CompletedTask, Start(startsCancelled));
        await outage.End();

        // Act
        await outage.DisposeAsync();

        // Assert
        startsCancelled.Count.ShouldBe(1);
    }

    private static Func<CancellationToken, Task> Start(List<bool> startsCancelled) =>
        token =>
        {
            startsCancelled.Add(token.IsCancellationRequested);
            return Task.CompletedTask;
        };
}
