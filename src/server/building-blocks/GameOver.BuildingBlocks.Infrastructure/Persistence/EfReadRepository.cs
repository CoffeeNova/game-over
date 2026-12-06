using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

public class EfReadRepository<T, TContext> : IReadRepository<T>
    where T : AggregateRoot
    where TContext : DbContext
{
    private readonly TContext _context;

    public EfReadRepository(TContext context)
    {
        _context = context;
    }

    public Task<T?> GetById(Guid id, CancellationToken cancellationToken) =>
        Query().FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<T?> FirstOrDefault(ISpecification<T> specification, CancellationToken cancellationToken) =>
        Apply(specification).FirstOrDefaultAsync(cancellationToken);

    public Task<TResult?> FirstOrDefault<TResult>(
        ISpecification<T, TResult> specification,
        CancellationToken cancellationToken
    ) => Apply(specification).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<T>> List(ISpecification<T> specification, CancellationToken cancellationToken) =>
        await Apply(specification).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TResult>> List<TResult>(
        ISpecification<T, TResult> specification,
        CancellationToken cancellationToken
    ) => await Apply(specification).ToListAsync(cancellationToken);

    public Task<bool> Any(ISpecification<T> specification, CancellationToken cancellationToken) =>
        Apply(specification, criteriaOnly: true).AnyAsync(cancellationToken);

    public Task<int> Count(ISpecification<T> specification, CancellationToken cancellationToken) =>
        Apply(specification, criteriaOnly: true).CountAsync(cancellationToken);

    private IQueryable<T> Query() => _context.Set<T>().AsNoTracking();

    private IQueryable<T> Apply(ISpecification<T> specification, bool criteriaOnly = false) =>
        RestrictedSpecificationEvaluator.Instance.GetQuery(Query(), specification, criteriaOnly);

    private IQueryable<TResult> Apply<TResult>(ISpecification<T, TResult> specification) =>
        RestrictedSpecificationEvaluator.Instance.GetQuery(Query(), specification);
}
