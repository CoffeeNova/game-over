using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Notifications.Application.Email;
using GameOver.Notifications.Contracts.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Notifications.UnitTests.Email;

public sealed class EmailSenderWorkerTests
{
    private const string Address = "probe@example.com";

    private FakeLogger<EmailSenderWorker> _workerLogger = null!;
    private FakeTimeProvider _time = null!;
    private IEmailTransport _transport = null!;
    private EmailQueue _queue = null!;
    private EmailSenderWorker _worker = null!;

    [SetUp]
    public void CreateWorker()
    {
        _workerLogger = new FakeLogger<EmailSenderWorker>();
        _time = new FakeTimeProvider();
        _transport = Substitute.For<IEmailTransport>();
        _queue = new EmailQueue(new FakeLogger<EmailQueue>());
        _worker = new EmailSenderWorker(_queue, _transport, _time, _workerLogger);
    }

    [TearDown]
    public void StopWorker() => _worker.Dispose();

    [Test]
    public async Task Worker_SendsQueuedEmail()
    {
        // Arrange
        QueueNotice();

        // Act
        await RunUntilDrained();

        // Assert
        await _transport.Received(1).Send(Address, Arg.Any<RenderedEmail>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Worker_RetriesThenSucceeds_WhenFirstAttemptFails()
    {
        // Arrange
        ReturnOutcomes(Task.FromException(new EmailTransportException(421)), Task.CompletedTask);
        QueueNotice();

        // Act
        await RunUntilDrained();

        // Assert
        await _transport.Received(2).Send(Address, Arg.Any<RenderedEmail>(), Arg.Any<CancellationToken>());
        _workerLogger.Collector.Count.ShouldBe(0);
    }

    [Test]
    public async Task Worker_LogsKindAndStatusOnly_WhenAllRetriesFail()
    {
        // Arrange
        ReturnOutcomes(Task.FromException(new EmailTransportException(451)));
        QueueNotice();

        // Act
        await RunUntilDrained();

        // Assert
        await _transport.Received(3).Send(Address, Arg.Any<RenderedEmail>(), Arg.Any<CancellationToken>());
        var record = _workerLogger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Error);
        record.Message.ShouldMatch(
            @"^Sending a AccountExists email with ID [0-9a-f-]{36} failed with SMTP status 451\.$"
        );
    }

    [Test]
    public async Task Worker_DoesNotRetry_WhenServerRejectsPermanently()
    {
        // Arrange
        ReturnOutcomes(Task.FromException(new EmailTransportException(550)), Task.CompletedTask);
        QueueNotice();

        // Act
        await RunUntilDrained();

        // Assert
        await _transport.Received(1).Send(Address, Arg.Any<RenderedEmail>(), Arg.Any<CancellationToken>());
        var record = _workerLogger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldEndWith("failed with SMTP status 550.");
    }

    [Test]
    public async Task Worker_LogsNoExceptionMessage_WhenTransportThrowsUnexpectedly()
    {
        // Arrange
        var failure = new InvalidOperationException("550 <probe@example.com> rejected");
        ReturnOutcomes(Task.FromException(failure));
        QueueNotice();

        // Act
        await RunUntilDrained();

        // Assert
        var record = _workerLogger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldNotContain("probe@");
        record.Message.ShouldNotContain("rejected");
        record.Exception.ShouldBeNull();
    }

    [Test]
    public async Task Worker_DoesNotFault_WhenTransportThrowsAfterCancellation()
    {
        // Arrange
        var pendingSend = new TaskCompletionSource();
        ReturnOutcomes(pendingSend.Task);
        QueueNotice();
        await _worker.StartAsync(CancellationToken.None);
        using var expiredShutdown = new CancellationTokenSource();
        await expiredShutdown.CancelAsync();
        await _worker.StopAsync(expiredShutdown.Token);

        // Act
        pendingSend.SetException(new InvalidOperationException("550 <probe@example.com> rejected"));

        // Assert
        var executeTask = _worker.ExecuteTask.ShouldNotBeNull();
        await executeTask.WaitAsync(TimeSpan.FromSeconds(10));
        executeTask.IsCompletedSuccessfully.ShouldBeTrue();
    }

    [Test]
    public async Task StopAsync_LogsQueuedCount_WhenShutdownTimesOutBeforeQueueIsEmpty()
    {
        // Arrange
        var sendStarted = new TaskCompletionSource();
        _transport
            .Send(default!, default!, default)
            .ReturnsForAnyArgs(_ =>
            {
                sendStarted.TrySetResult();
                return new TaskCompletionSource().Task;
            });
        QueueNotice();
        QueueNotice();
        QueueNotice();
        await _worker.StartAsync(CancellationToken.None);
        await sendStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using var expiredShutdown = new CancellationTokenSource();
        await expiredShutdown.CancelAsync();

        // Act
        await _worker.StopAsync(expiredShutdown.Token);

        // Assert
        var record = _workerLogger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Warning);
        record.Message.ShouldBe("Email sender stopped before the queue was empty; 2 queued emails were not sent.");
    }

    [Test]
    public async Task Worker_DrainsQueue_WhenStopping()
    {
        // Arrange
        var firstSend = new TaskCompletionSource();
        ReturnOutcomes(firstSend.Task, Task.CompletedTask);
        QueueNotice();
        QueueNotice();
        QueueNotice();
        await _worker.StartAsync(CancellationToken.None);

        // Act
        var stopping = _worker.StopAsync(CancellationToken.None);
        firstSend.SetResult();
        await stopping.WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        await _transport.Received(3).Send(Address, Arg.Any<RenderedEmail>(), Arg.Any<CancellationToken>());
    }

    private void QueueNotice() => _queue.QueueAccountExistsNotice(new AccountExistsNotice(Address, Locale.Default));

    private void ReturnOutcomes(params Task[] outcomes) =>
        _transport.Send(default!, default!, default).ReturnsForAnyArgs(outcomes[0], outcomes[1..]);

    // Stopping completes the queue and waits for the worker to finish what is queued; fake time is moved on so the
    // retry delays elapse.
    private async Task RunUntilDrained()
    {
        await _worker.StartAsync(CancellationToken.None);
        var stopping = _worker.StopAsync(CancellationToken.None);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!stopping.IsCompleted)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(5, timeout.Token);
        }

        await stopping;
    }
}
