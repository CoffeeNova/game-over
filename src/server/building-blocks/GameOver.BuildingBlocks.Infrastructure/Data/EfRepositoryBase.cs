using Ardalis.Specification;
using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

internal abstract class EfRepositoryBase<T>
    where T : AggregateRoot
{
    protected abstract IQueryable<T> Aggregates { get; }

    public Task<T?> GetById(Guid id, CancellationToken cancellationToken) =>
        Aggregates.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<T?> FirstOrDefault(ISpecification<T> specification, CancellationToken cancellationToken) =>
        Apply(specification).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<T>> List(ISpecification<T> specification, CancellationToken cancellationToken) =>
        await Apply(specification).ToListAsync(cancellationToken);

    public Task<bool> Any(ISpecification<T> specification, CancellationToken cancellationToken) =>
        Apply(specification, criteriaOnly: true).AnyAsync(cancellationToken);

    public Task<int> Count(ISpecification<T> specification, CancellationToken cancellationToken) =>
        Apply(specification, criteriaOnly: true).CountAsync(cancellationToken);

    private IQueryable<T> Apply(ISpecification<T> specification, bool criteriaOnly = false) =>
        RestrictedSpecificationEvaluator.Instance.GetQuery(Aggregates, specification, criteriaOnly);
}
