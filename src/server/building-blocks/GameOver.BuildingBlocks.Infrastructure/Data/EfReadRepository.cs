using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

internal sealed class EfReadRepository<T, TContext> : EfRepositoryBase<T>, IReadRepository<T>
    where T : AggregateRoot
    where TContext : DbContext
{
    private readonly TContext _context;

    public EfReadRepository(TContext context)
    {
        _context = context;
    }

    protected override IQueryable<T> Aggregates => _context.Set<T>().AsNoTracking();

    public Task<TResult?> FirstOrDefault<TResult>(
        ISpecification<T, TResult> specification,
        CancellationToken cancellationToken
    ) => Apply(specification).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<TResult>> List<TResult>(
        ISpecification<T, TResult> specification,
        CancellationToken cancellationToken
    ) => await Apply(specification).ToListAsync(cancellationToken);

    private IQueryable<TResult> Apply<TResult>(ISpecification<T, TResult> specification) =>
        RestrictedSpecificationEvaluator.Instance.GetQuery(Aggregates, specification);
}
