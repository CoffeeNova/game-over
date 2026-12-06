using Ardalis.Specification;
using GameOver.BuildingBlocks.Domain;

namespace GameOver.BuildingBlocks.Application.Persistence;

/// <summary>
/// Tracked access to aggregates for changes. Repositories never save; <see cref="IUnitOfWork"/> does.
/// </summary>
public interface IRepository<T>
    where T : AggregateRoot
{
    Task<T?> GetById(Guid id, CancellationToken cancellationToken);

    Task<T?> FirstOrDefault(ISpecification<T> specification, CancellationToken cancellationToken);

    Task<IReadOnlyList<T>> List(ISpecification<T> specification, CancellationToken cancellationToken);

    Task<bool> Any(ISpecification<T> specification, CancellationToken cancellationToken);

    Task<int> Count(ISpecification<T> specification, CancellationToken cancellationToken);

    void Add(T aggregate);

    void Remove(T aggregate);
}
