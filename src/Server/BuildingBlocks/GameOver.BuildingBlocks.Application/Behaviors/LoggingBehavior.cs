using System.Diagnostics;
using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.BuildingBlocks.Application.Behaviors;

public sealed partial class LoggingBehavior<TMessage, TResponse> : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IMessage
{
    private readonly ILogger<LoggingBehavior<TMessage, TResponse>> _logger;

    public LoggingBehavior(ILogger<LoggingBehavior<TMessage, TResponse>> logger)
    {
        _logger = logger;
    }

    public async ValueTask<TResponse> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(next);
        var messageType = typeof(TMessage).Name;
        LogHandling(messageType);
        var start = Stopwatch.GetTimestamp();
        var response = await next(message, cancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(start);
        LogHandled(messageType, elapsed.TotalMilliseconds);
        return response;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Handling {MessageType}")]
    private partial void LogHandling(string messageType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Handled {MessageType} in {ElapsedMilliseconds} ms")]
    private partial void LogHandled(string messageType, double elapsedMilliseconds);
}
