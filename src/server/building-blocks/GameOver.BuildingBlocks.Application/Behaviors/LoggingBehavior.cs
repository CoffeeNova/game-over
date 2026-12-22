using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.BuildingBlocks.Application.Behaviors;

public sealed class LoggingBehavior<TMessage, TResponse> : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IMessage
{
    private readonly ILogger<LoggingBehavior<TMessage, TResponse>> _logger;
    private readonly TimeProvider _time;

    public LoggingBehavior(ILogger<LoggingBehavior<TMessage, TResponse>> logger, TimeProvider time)
    {
        _logger = logger;
        _time = time;
    }

    public async ValueTask<TResponse> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(next);
        var messageType = typeof(TMessage).Name;
        _logger.LogInformation("Handling {MessageType}", messageType);
        var start = _time.GetTimestamp();
        var response = await next(message, cancellationToken);
        var elapsed = _time.GetElapsedTime(start);
        _logger.LogInformation(
            "Handled {MessageType} in {ElapsedMilliseconds} ms",
            messageType,
            elapsed.TotalMilliseconds
        );
        return response;
    }
}
