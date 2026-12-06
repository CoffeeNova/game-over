using Ardalis.Specification;
using GameOver.BuildingBlocks.Domain;

namespace GameOver.BuildingBlocks.Application.Persistence;

/// <summary>
/// Read-only access to aggregates without change tracking. New queries are new specifications, never new methods.
/// </summary>
public interface IReadRepository<T>
    where T : AggregateRoot
{
    Task<T?> GetById(Guid id, CancellationToken cancellationToken);

    Task<T?> FirstOrDefault(ISpecification<T> specification, CancellationToken cancellationToken);

    Task<TResult?> FirstOrDefault<TResult>(
        ISpecification<T, TResult> specification,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<T>> List(ISpecification<T> specification, CancellationToken cancellationToken);

    Task<IReadOnlyList<TResult>> List<TResult>(
        ISpecification<T, TResult> specification,
        CancellationToken cancellationToken
    );

    Task<bool> Any(ISpecification<T> specification, CancellationToken cancellationToken);

    Task<int> Count(ISpecification<T> specification, CancellationToken cancellationToken);
}
