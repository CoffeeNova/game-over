using Ardalis.Specification;
using GameOver.Windows.Domain;

namespace GameOver.Windows.Application.Data;

/// <summary>
/// Tracked access to aggregates for changes. Repositories never save; <see cref="IUnitOfWork"/> does.
/// </summary>
public interface IRepository<T>
    where T : AggregateRoot
{
    Task<T?> GetById(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<T>> List(ISpecification<T> specification, CancellationToken cancellationToken);

    void Add(T aggregate);
}
