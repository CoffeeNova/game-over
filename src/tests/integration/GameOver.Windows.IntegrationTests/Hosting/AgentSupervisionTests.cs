using GameOver.Windows.Application.Agents;
using GameOver.Windows.Service.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

public class AgentSupervisionTests
{
    private static readonly TimeSpan _limit = TimeSpan.FromSeconds(5);
    private IAgentSupervisor _supervisor = null!;
    private AgentSupervision _service = null!;

    [SetUp]
    public void SetUp()
    {
        _supervisor = Substitute.For<IAgentSupervisor>();
        _service = new AgentSupervision(_supervisor);
    }

    [TearDown]
    public void TearDown() => _service.Dispose();

    [Test]
    public async Task StopAsync_CancelsSupervisor_WhenServiceStops()
    {
        // Arrange
        var running = new TaskCompletionSource<CancellationToken>();
        _supervisor
            .Run(Arg.Any<CancellationToken>())
            .Returns(call => RunUntilCancelled(running, call.Arg<CancellationToken>()));
        await _service.StartAsync(Token);
        var token = await running.Task.WaitAsync(_limit, Token);

        // Act
        await _service.StopAsync(Token);

        // Assert
        token.IsCancellationRequested.ShouldBeTrue();
        _service.ExecuteTask!.IsCompletedSuccessfully.ShouldBeTrue();
    }

    [Test]
    public async Task ExecuteAsync_Fails_WhenSupervisorThrows()
    {
        // Arrange
        _supervisor
            .Run(Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("boom")));

        // Act
        await _service.StartAsync(Token);

        // Assert
        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            _service.ExecuteTask!.WaitAsync(_limit, Token)
        );
        exception.Message.ShouldBe("boom");
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static async Task RunUntilCancelled(
        TaskCompletionSource<CancellationToken> running,
        CancellationToken cancellationToken
    )
    {
        var cancelled = new TaskCompletionSource();
        await using var registration = cancellationToken.Register(cancelled.SetResult);
        running.SetResult(cancellationToken);
        await cancelled.Task;
    }
}
