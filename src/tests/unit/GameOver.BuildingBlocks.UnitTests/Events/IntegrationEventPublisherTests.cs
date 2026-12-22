using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Contracts;
using GameOver.BuildingBlocks.Infrastructure.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.BuildingBlocks.UnitTests.Events;

[TestFixture]
public sealed class IntegrationEventPublisherTests
{
    private const string PrivatePayload = "private-payload";
    private const string PrivateInnerMessage = "private-inner-message";

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Publish_CallsEveryHandler_WhenHandlersAreRegistered()
    {
        // Arrange
        var first = new List<TestEvent>();
        var second = new List<TestEvent>();
        var message = new TestEvent("payload");
        using var provider = new ServiceCollection().AddRecorder(first).AddRecorder(second).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var publisher = new IntegrationEventPublisher(
            scope.ServiceProvider,
            new FakeLogger<IntegrationEventPublisher>()
        );

        // Act
        await publisher.Publish(message, Cancellation);

        // Assert
        first.ShouldHaveSingleItem().ShouldBe(message);
        second.ShouldHaveSingleItem().ShouldBe(message);
    }

    [Test]
    public async Task Publish_CallsRemainingHandlers_WhenOneHandlerThrows()
    {
        // Arrange
        var received = new List<TestEvent>();
        var message = new TestEvent(PrivatePayload);
        using var provider = new ServiceCollection()
            .AddIntegrationEventHandler<TestEvent, ThrowingHandler>()
            .AddRecorder(received)
            .BuildServiceProvider();
        using var scope = provider.CreateScope();
        var logger = new FakeLogger<IntegrationEventPublisher>();

        // Act
        await new IntegrationEventPublisher(scope.ServiceProvider, logger).Publish(message, Cancellation);

        // Assert
        received.ShouldHaveSingleItem().ShouldBe(message);
        var error = AssertSingleError(logger, message.Content);
        error.Message.ShouldContain(nameof(ThrowingHandler));
        error
            .GetStructuredStateValue("ExceptionStackTrace")
            .ShouldNotBeNull()
            .ShouldContain($"{nameof(ThrowingHandler)}.Handle");
    }

    [Test]
    public async Task Publish_LogsErrorAndSkipsHandlers_WhenHandlersCannotBeCreated()
    {
        // Arrange
        var received = new List<TestEvent>();
        var message = new TestEvent(PrivatePayload);
        using var provider = new ServiceCollection()
            .AddRecorder(received)
            .AddScoped(CreateBrokenHandler)
            .BuildServiceProvider();
        using var scope = provider.CreateScope();
        var logger = new FakeLogger<IntegrationEventPublisher>();

        // Act
        await new IntegrationEventPublisher(scope.ServiceProvider, logger).Publish(message, Cancellation);

        // Assert
        received.ShouldBeEmpty();
        var error = AssertSingleError(logger, message.Content);
        error
            .GetStructuredStateValue("ExceptionStackTrace")
            .ShouldNotBeNull()
            .ShouldContain(nameof(CreateBrokenHandler));
    }

    [Test]
    public async Task Publish_Completes_WhenNoHandlerIsRegistered()
    {
        // Arrange
        using var provider = new ServiceCollection().BuildServiceProvider();
        using var scope = provider.CreateScope();
        var logger = new FakeLogger<IntegrationEventPublisher>();

        // Act
        await new IntegrationEventPublisher(scope.ServiceProvider, logger).Publish(
            new TestEvent("payload"),
            Cancellation
        );

        // Assert
        logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    [Test]
    public async Task Publish_DoesNotThrow_WhenHandlerThrows()
    {
        // Arrange
        using var provider = new ServiceCollection()
            .AddIntegrationEventHandler<TestEvent, ThrowingHandler>()
            .BuildServiceProvider();
        using var scope = provider.CreateScope();
        var publisher = new IntegrationEventPublisher(
            scope.ServiceProvider,
            new FakeLogger<IntegrationEventPublisher>()
        );

        // Act / Assert
        await Should.NotThrowAsync(() => publisher.Publish(new TestEvent("payload"), Cancellation));
    }

    private static FakeLogRecord AssertSingleError(FakeLogger<IntegrationEventPublisher> logger, string eventContent)
    {
        var error = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        error.Level.ShouldBe(LogLevel.Error);
        error.Message.ShouldContain(nameof(TestEvent));
        error.Message.ShouldNotContain(eventContent);
        error.Message.ShouldNotContain(PrivateInnerMessage);
        error.Exception.ShouldBeNull();
        error.GetStructuredStateValue("ExceptionType").ShouldBe(typeof(InvalidOperationException).FullName);
        error.GetStructuredStateValue("ExceptionStackTrace").ShouldNotBeNull().ShouldNotContain(".cs:");
        return error;
    }

    private static IIntegrationEventHandler<TestEvent> CreateBrokenHandler(IServiceProvider _) =>
        throw new InvalidOperationException(PrivatePayload, new FormatException(PrivateInnerMessage));

    private sealed class ThrowingHandler : IIntegrationEventHandler<TestEvent>
    {
        public Task Handle(TestEvent integrationEvent, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(integrationEvent.Content, new FormatException(PrivateInnerMessage));
    }

    internal sealed record TestEvent(string Content) : IIntegrationEvent
    {
        public Guid FamilyId { get; } = Guid.NewGuid();
    }
}

internal static class IntegrationEventRecorderRegistration
{
    extension(IServiceCollection services)
    {
        internal IServiceCollection AddRecorder(List<IntegrationEventPublisherTests.TestEvent> messages) =>
            services.AddScoped<IIntegrationEventHandler<IntegrationEventPublisherTests.TestEvent>>(
                _ => new RecordingHandler(messages)
            );
    }

    private sealed class RecordingHandler : IIntegrationEventHandler<IntegrationEventPublisherTests.TestEvent>
    {
        private readonly List<IntegrationEventPublisherTests.TestEvent> _messages;

        public RecordingHandler(List<IntegrationEventPublisherTests.TestEvent> messages)
        {
            _messages = messages;
        }

        public Task Handle(
            IntegrationEventPublisherTests.TestEvent integrationEvent,
            CancellationToken cancellationToken
        )
        {
            _messages.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }
}
