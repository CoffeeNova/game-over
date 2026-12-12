using System.Runtime.CompilerServices;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Contracts.Errors;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Commits the module's unit of work after a command succeeds. A union result whose case is an <see cref="IError"/>
/// is not committed. The unit of work is resolved by the command's assembly name (the module key).
/// </summary>
public sealed class TransactionBehavior<TMessage, TResponse> : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IBaseCommand
{
    private readonly IServiceProvider _serviceProvider;

    public TransactionBehavior(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async ValueTask<TResponse> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(next);
        var response = await next(message, cancellationToken);
        if (response is IUnion { Value: IError })
            return response;

        var moduleKey = typeof(TMessage).Assembly.GetName().Name;
        var unitOfWork = _serviceProvider.GetKeyedService<IUnitOfWork>(moduleKey)
            ?? throw new InvalidOperationException(
                $"No unit of work is registered for module '{moduleKey}', which sends command '{typeof(TMessage).Name}'."
            );
        await unitOfWork.SaveChanges(cancellationToken);
        return response;
    }
}
