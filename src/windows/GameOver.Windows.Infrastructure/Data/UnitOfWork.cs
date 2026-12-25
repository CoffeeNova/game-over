using GameOver.Windows.Application.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Windows.Infrastructure.Data;

internal sealed class UnitOfWork<TContext> : IUnitOfWork
    where TContext : DbContext
{
    private readonly TContext _context;

    public UnitOfWork(TContext context) => _context = context;

    public Task<int> SaveChanges(CancellationToken cancellationToken) => _context.SaveChangesAsync(cancellationToken);
}
