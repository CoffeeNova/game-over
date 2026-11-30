using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

public class EfRepository<T, TContext> : IRepository<T>
    where T : AggregateRoot
    where TContext : DbContext
{
    private readonly TContext _context;

    public EfRepository(TContext context)
    {
        _context = context;
    }

    public Task<T?> GetById(Guid id, CancellationToken cancellationToken) =>
        _context.Set<T>().FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<T?> FirstOrDefault(ISpecification<T> specification, CancellationToken cancellationToken) =>
        Apply(specification).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<T>> List(ISpecification<T> specification, CancellationToken cancellationToken) =>
        await Apply(specification).ToListAsync(cancellationToken);

    public Task<bool> Any(ISpecification<T> specification, CancellationToken cancellationToken) =>
        Apply(specification, criteriaOnly: true).AnyAsync(cancellationToken);

    public Task<int> Count(ISpecification<T> specification, CancellationToken cancellationToken) =>
        Apply(specification, criteriaOnly: true).CountAsync(cancellationToken);

    public void Add(T aggregate) => _context.Set<T>().Add(aggregate);

    public void Remove(T aggregate) => _context.Set<T>().Remove(aggregate);

    private IQueryable<T> Apply(ISpecification<T> specification, bool criteriaOnly = false) =>
        RestrictedSpecificationEvaluator.Instance.GetQuery(_context.Set<T>(), specification, criteriaOnly);
}
