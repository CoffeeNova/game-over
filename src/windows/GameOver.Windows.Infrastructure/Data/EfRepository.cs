using Ardalis.Specification;
using Ardalis.Specification.EntityFrameworkCore;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Windows.Infrastructure.Data;

internal sealed class EfRepository<T, TContext> : IRepository<T>
    where T : AggregateRoot
    where TContext : DbContext
{
    private readonly TContext _context;

    public EfRepository(TContext context) => _context = context;

    // FindAsync, not a query: it also returns an aggregate that this operation added but has not committed.
    public async Task<T?> GetById(Guid id, CancellationToken cancellationToken) =>
        await _context.Set<T>().FindAsync([id], cancellationToken);

    public async Task<IReadOnlyList<T>> List(ISpecification<T> specification, CancellationToken cancellationToken) =>
        await SpecificationEvaluator.Default.GetQuery(_context.Set<T>(), specification).ToListAsync(cancellationToken);

    public void Add(T aggregate) => _context.Set<T>().Add(aggregate);
}
