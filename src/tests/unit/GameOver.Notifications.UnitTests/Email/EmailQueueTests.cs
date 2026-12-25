using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Notifications.Application.Email;
using GameOver.Notifications.Contracts.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Notifications.UnitTests.Email;

public sealed class EmailQueueTests
{
    private const string Address = "probe@example.com";
    private const int Capacity = 1000;

    private FakeLogger<EmailQueue> _logger = null!;

    [SetUp]
    public void CreateLogger() => _logger = new FakeLogger<EmailQueue>();

    [Test]
    public void Queue_ReturnsImmediately_WhenChannelIsFull()
    {
        // Arrange
        var queue = new EmailQueue(_logger);
        FillQueue(queue);

        // Act
        var queueOneMore = () => queue.QueueAccountExistsNotice(new AccountExistsNotice(Address, Locale.Default));

        // Assert
        Should.CompleteIn(queueOneMore, TimeSpan.FromSeconds(1));
        queue.Reader.Count.ShouldBe(Capacity);
    }

    [Test]
    public void Queue_LogsWarningWithoutAddress_WhenDropping()
    {
        // Arrange
        var queue = new EmailQueue(_logger);
        FillQueue(queue);

        // Act
        queue.QueueAccountExistsNotice(new AccountExistsNotice(Address, Locale.Default));

        // Assert
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Warning);
        record.Message.ShouldMatch(@"^Email queue is full; dropped a AccountExists email with ID [0-9a-f-]{36}\.$");
    }

    [Test]
    public void Queue_LogsWarningWithoutAddress_WhenQueueIsCompleted()
    {
        // Arrange
        var queue = new EmailQueue(_logger);
        queue.Complete();

        // Act
        queue.QueueAccountExistsNotice(new AccountExistsNotice(Address, Locale.Default));

        // Assert
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Warning);
        record.Message.ShouldMatch(@"^Email queue is closed; dropped a AccountExists email with ID [0-9a-f-]{36}\.$");
    }

    [Test]
    public void Queue_RendersVerificationEmail_WhenQueued()
    {
        // Arrange
        var queue = new EmailQueue(_logger);
        var link = new Uri("https://example.test/verify-email?token=abc");

        // Act
        queue.QueueVerificationEmail(new VerificationEmail(Address, Locale.Default, link));

        // Assert
        queue.Reader.TryRead(out var email).ShouldBeTrue();
        email.Kind.ShouldBe(EmailKind.Verification);
        email.To.ShouldBe(Address);
        email.Content.TextBody.ShouldContain(link.AbsoluteUri);
    }

    private static void FillQueue(EmailQueue queue)
    {
        for (var index = 0; index < Capacity; index++)
            queue.QueueAccountExistsNotice(new AccountExistsNotice(Address, Locale.Default));
    }
}
