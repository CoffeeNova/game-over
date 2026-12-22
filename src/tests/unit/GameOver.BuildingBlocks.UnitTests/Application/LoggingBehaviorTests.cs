using GameOver.BuildingBlocks.Application.Behaviors;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.BuildingBlocks.UnitTests.Application;

public sealed class LoggingBehaviorTests
{
    [Test]
    public async Task Handle_LogsMessageTypeName_WhenHandled()
    {
        // Arrange
        var logger = new FakeLogger<LoggingBehavior<TestCommand, TestResult>>();
        var behavior = new LoggingBehavior<TestCommand, TestResult>(logger, TimeProvider.System);

        // Act
        await behavior.Handle(new TestCommand(), (_, _) => new ValueTask<TestResult>(new TestSuccess()), default);

        // Assert
        logger.Collector.GetSnapshot().ShouldContain(record => record.Message.Contains(nameof(TestCommand)));
    }
}
