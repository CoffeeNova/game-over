using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.Identity.Application.Parents.CreateParent;

public sealed class CreateParentHandler : ICommandHandler<CreateParentCommand, CreateParentResult>
{
    private readonly IParentLogins _logins;
    private readonly TimeProvider _time;
    private readonly ILogger<CreateParentHandler> _logger;

    public CreateParentHandler(IParentLogins logins, TimeProvider time, ILogger<CreateParentHandler> logger)
    {
        _logins = logins;
        _time = time;
        _logger = logger;
    }

    public async ValueTask<CreateParentResult> Handle(CreateParentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await _logins.Lock(command.Account, cancellationToken);
        var existingId = await _logins.FindParentId(command.Account, cancellationToken);
        if (existingId is { } id)
            return new CreateParentResult(id, false);

        var createdId = _logins.Add(command.Account, _time.GetUtcNow());
        _logger.LogInformation("Parent {ParentId} created.", createdId);
        return new CreateParentResult(createdId, true);
    }
}
