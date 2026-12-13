using GameOver.BuildingBlocks.Application.Data;
using GameOver.Identity.Application.Parents.Specifications;
using GameOver.Identity.Domain.Parents;
using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.Identity.Application.Parents.CreateParent;

public sealed class CreateParentHandler : ICommandHandler<CreateParentCommand, CreateParentResult>
{
    private readonly IParentLock _lock;
    private readonly IRepository<Parent> _parents;
    private readonly TimeProvider _time;
    private readonly ILogger<CreateParentHandler> _logger;

    public CreateParentHandler(
        IParentLock parentLock,
        IRepository<Parent> parents,
        TimeProvider time,
        ILogger<CreateParentHandler> logger
    )
    {
        _lock = parentLock;
        _parents = parents;
        _time = time;
        _logger = logger;
    }

    public async ValueTask<CreateParentResult> Handle(CreateParentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await _lock.Acquire(command.Account, cancellationToken);
        var existing = await _parents.FirstOrDefault(new ParentByProviderAccount(command.Account), cancellationToken);
        if (existing is not null)
            return Update(existing, command);

        var parent = Parent.Create(
            command.Account.Issuer,
            command.Account.Subject,
            command.VerifiedEmail,
            command.Login,
            Now
        );
        _parents.Add(parent);
        _logger.LogInformation("Creating parent {ParentId}.", parent.Id);
        return new CreateParentResult(parent.Id, true, parent.Login);
    }

    private DateTimeOffset Now => _time.GetUtcNow();

    private CreateParentResult Update(Parent parent, CreateParentCommand command)
    {
        if (parent.UpdateEmail(command.VerifiedEmail))
            _logger.LogInformation("Parent {ParentId} email updated.", parent.Id);
        if (parent.UpdateLogin(command.Login))
            _logger.LogInformation("Parent {ParentId} login updated.", parent.Id);

        return new CreateParentResult(parent.Id, false, parent.Login);
    }
}
