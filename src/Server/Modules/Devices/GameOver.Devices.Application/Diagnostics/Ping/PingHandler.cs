using Mediator;

namespace GameOver.Devices.Application.Diagnostics.Ping;

public sealed class PingHandler : ICommandHandler<PingCommand, PingResult>
{
    public ValueTask<PingResult> Handle(PingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ValueTask.FromResult<PingResult>(command.Reject ? new PingRejectedError() : new Pong());
    }
}
