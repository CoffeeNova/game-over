using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Contracts;
using GameOver.BuildingBlocks.Domain;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.BuildingBlocks.UnitTests.Events;

public sealed class IntegrationEventDispatcherTests
{
    private const string EventName = "test.note-added";
    private const string PrivatePayload = "private-payload";
    private const string PrivateMessage = "private-message";
    private const string PrivateInnerMessage = "private-inner-message";

    private readonly Guid _familyId = Guid.NewGuid();

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private string Payload => $$"""{"FamilyId":"{{_familyId}}","Content":"{{PrivatePayload}}"}""";

    [Test]
    public async Task Dispatch_CallsEveryHandler_WhenHandlersAreRegistered()
    {
        // Arrange
        await using var provider = Provider(services =>
            services
                .AddIntegrationEventHandler<NoteAdded, FirstHandler>()
                .AddIntegrationEventHandler<NoteAdded, SecondHandler>()
        );

        // Act
        var result = await Dispatch(provider, EventName, Payload);

        // Assert
        result.ShouldBe(DeliveryResult.Delivered);
        Calls(provider).Select(call => call.Handler).ShouldBe([nameof(FirstHandler), nameof(SecondHandler)]);
        Calls(provider).ShouldAllBe(call => call.Event == new NoteAdded(_familyId, PrivatePayload));
    }

    [Test]
    public async Task Dispatch_CallsRemainingHandlers_WhenOneHandlerThrows()
    {
        // Arrange
        await using var provider = Provider(services =>
            services
                .AddIntegrationEventHandler<NoteAdded, ThrowingHandler>()
                .AddIntegrationEventHandler<NoteAdded, SecondHandler>()
        );

        // Act
        var result = await Dispatch(provider, EventName, Payload);

        // Assert
        result.ShouldBe(DeliveryResult.Failed);
        Calls(provider).ShouldHaveSingleItem().Event.ShouldBe(new NoteAdded(_familyId, PrivatePayload));
        AssertHandlerError(provider, nameof(ThrowingHandler), $"{nameof(ThrowingHandler)}.Handle");
    }

    [Test]
    public async Task Dispatch_CallsRemainingHandlers_WhenOneHandlerCannotBeCreated()
    {
        // Arrange
        await using var provider = Provider(services =>
            services
                .AddIntegrationEventHandler<NoteAdded, BrokenHandler>()
                .AddIntegrationEventHandler<NoteAdded, SecondHandler>()
        );

        // Act
        var result = await Dispatch(provider, EventName, Payload);

        // Assert
        result.ShouldBe(DeliveryResult.Failed);
        Calls(provider).ShouldHaveSingleItem().Handler.ShouldBe(nameof(SecondHandler));
        AssertHandlerError(provider, nameof(BrokenHandler), $"{nameof(BrokenHandler)}..ctor");
    }

    [Test]
    public async Task Dispatch_ReturnsDelivered_WhenNoHandlerIsRegistered()
    {
        // Arrange
        await using var provider = Provider(_ => { });

        // Act
        var result = await Dispatch(provider, EventName, Payload);

        // Assert
        result.ShouldBe(DeliveryResult.Delivered);
        Logs(provider).ShouldBeEmpty();
    }

    [Test]
    public async Task Dispatch_ReturnsFailed_WhenEventNameIsUnknown()
    {
        // Arrange
        await using var provider = Provider(services => services.AddIntegrationEventHandler<NoteAdded, FirstHandler>());

        // Act
        var result = await Dispatch(provider, "test.unknown", Payload);

        // Assert
        result.ShouldBe(DeliveryResult.Failed);
        Calls(provider).ShouldBeEmpty();
        AssertPrivateError(provider).Message.ShouldContain("test.unknown");
    }

    [Test]
    public async Task Dispatch_ReturnsFailed_WhenPayloadIsUnreadable()
    {
        // Arrange
        await using var provider = Provider(services => services.AddIntegrationEventHandler<NoteAdded, FirstHandler>());

        // Act
        var result = await Dispatch(provider, EventName, $$"""{"Content":"{{PrivatePayload}}"}""");

        // Assert
        result.ShouldBe(DeliveryResult.Failed);
        Calls(provider).ShouldBeEmpty();
        AssertPrivateError(provider).Message.ShouldContain(EventName);
    }

    [Test]
    public async Task Dispatch_GivesHandlerSystemCallerAndFamilyOfEvent_WhenCalled()
    {
        // Arrange
        await using var provider = Provider(services => services.AddIntegrationEventHandler<NoteAdded, FirstHandler>());

        // Act
        await Dispatch(provider, EventName, Payload);

        // Assert
        var caller = Calls(provider).ShouldHaveSingleItem().Caller;
        caller.Caller.ShouldBeOfType<SystemCaller>();
        caller.FamilyIds.ShouldBe([_familyId]);
    }

    [Test]
    public async Task Dispatch_GivesEveryHandlerItsOwnScope_WhenSeveralAreRegistered()
    {
        // Arrange
        await using var provider = Provider(services =>
            services
                .AddIntegrationEventHandler<NoteAdded, FirstHandler>()
                .AddIntegrationEventHandler<NoteAdded, SecondHandler>()
        );

        // Act
        await Dispatch(provider, EventName, Payload);

        // Assert
        var calls = Calls(provider);
        calls.Count.ShouldBe(2);
        calls[0].Caller.ShouldNotBeSameAs(calls[1].Caller);
    }

    [Test]
    public async Task Dispatch_Throws_WhenCancelled()
    {
        // Arrange
        await using var provider = Provider(services =>
            services.AddIntegrationEventHandler<NoteAdded, CancellationObservingHandler>()
        );
        var dispatcher = provider.GetRequiredService<IIntegrationEventDispatcher>();

        // Act
        var dispatch = dispatcher.Dispatch(EventName, _familyId, Payload, new CancellationToken(canceled: true));

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(dispatch);
        Logs(provider).ShouldBeEmpty();
    }

    private Task<DeliveryResult> Dispatch(ServiceProvider provider, string name, string payload) =>
        provider.GetRequiredService<IIntegrationEventDispatcher>().Dispatch(name, _familyId, payload, Cancellation);

    private static ServiceProvider Provider(Action<IServiceCollection> register)
    {
        var services = new ServiceCollection()
            .AddFakeLogging()
            .AddCallerContext()
            .AddBuildingBlocksInfrastructure()
            .AddSingleton(new List<HandlerCall>())
            .AddIntegrationEvent<NoteAddedDomainEvent, NoteAdded>(EventName, added => new NoteAdded(
                added.FamilyId,
                added.Content
            ));
        register(services);
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static List<HandlerCall> Calls(ServiceProvider provider) =>
        provider.GetRequiredService<List<HandlerCall>>();

    private static IReadOnlyList<FakeLogRecord> Logs(ServiceProvider provider) =>
        provider.GetFakeLogCollector().GetSnapshot();

    private static void AssertHandlerError(ServiceProvider provider, string handler, string frame)
    {
        var error = AssertPrivateError(provider);
        error.Message.ShouldContain(handler);
        error.Message.ShouldContain(nameof(NoteAdded));
        error.GetStructuredStateValue("ExceptionType").ShouldBe(typeof(InvalidOperationException).FullName);
        var stackTrace = error.GetStructuredStateValue("ExceptionStackTrace").ShouldNotBeNull();
        stackTrace.ShouldContain(frame);
        stackTrace.ShouldNotContain(".cs:");
    }

    private static FakeLogRecord AssertPrivateError(ServiceProvider provider)
    {
        var error = Logs(provider).ShouldHaveSingleItem();
        error.Level.ShouldBe(LogLevel.Error);
        error.Exception.ShouldBeNull();
        foreach (var secret in new[] { PrivatePayload, PrivateMessage, PrivateInnerMessage })
        {
            error.Message.ShouldNotContain(secret);
            string.Join('\n', error.StructuredState.ShouldNotBeNull()).ShouldNotContain(secret);
        }

        return error;
    }

    private static InvalidOperationException PrivateFailure() =>
        new(PrivateMessage, new FormatException(PrivateInnerMessage));

    private sealed record NoteAddedDomainEvent(Guid FamilyId, string Content) : IDomainEvent;

    private sealed record NoteAdded(Guid FamilyId, string Content) : IIntegrationEvent;

    private sealed record HandlerCall(string Handler, NoteAdded Event, ICallerContext Caller);

    private abstract class RecordingHandler : IIntegrationEventHandler<NoteAdded>
    {
        private readonly List<HandlerCall> _calls;
        private readonly ICallerContext _caller;

        protected RecordingHandler(List<HandlerCall> calls, ICallerContext caller)
        {
            _calls = calls;
            _caller = caller;
        }

        public Task Handle(NoteAdded integrationEvent, CancellationToken cancellationToken)
        {
            _calls.Add(new HandlerCall(GetType().Name, integrationEvent, _caller));
            return Task.CompletedTask;
        }
    }

    private sealed class FirstHandler : RecordingHandler
    {
        public FirstHandler(List<HandlerCall> calls, ICallerContext caller)
            : base(calls, caller) { }
    }

    private sealed class SecondHandler : RecordingHandler
    {
        public SecondHandler(List<HandlerCall> calls, ICallerContext caller)
            : base(calls, caller) { }
    }

    private sealed class ThrowingHandler : IIntegrationEventHandler<NoteAdded>
    {
        public Task Handle(NoteAdded integrationEvent, CancellationToken cancellationToken) => throw PrivateFailure();
    }

    private sealed class BrokenHandler : IIntegrationEventHandler<NoteAdded>
    {
        public BrokenHandler()
        {
            throw PrivateFailure();
        }

        public Task Handle(NoteAdded integrationEvent, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class CancellationObservingHandler : IIntegrationEventHandler<NoteAdded>
    {
        public Task Handle(NoteAdded integrationEvent, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }
}
