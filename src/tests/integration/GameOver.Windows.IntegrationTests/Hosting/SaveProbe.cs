using GameOver.Windows.Application.Data;

namespace GameOver.Windows.IntegrationTests.Hosting;

// Counts finished saves and the units of work that made them, one per scope.
internal sealed class SaveProbe : IDisposable
{
    private readonly SemaphoreSlim _finished = new(0);
    private int _units;

    public int Units => _units;

    public IUnitOfWork Wrap(IUnitOfWork inner)
    {
        Interlocked.Increment(ref _units);
        return new ProbedUnitOfWork(inner, _finished);
    }

    public async Task WaitForSaves(int count, CancellationToken cancellationToken)
    {
        for (var save = 0; save < count; save++)
        {
            var finished = await _finished.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            finished.ShouldBeTrue("The expected save did not happen.");
        }
    }

    public void Dispose() => _finished.Dispose();

    private sealed class ProbedUnitOfWork : IUnitOfWork
    {
        private readonly IUnitOfWork _inner;
        private readonly SemaphoreSlim _finished;

        public ProbedUnitOfWork(IUnitOfWork inner, SemaphoreSlim finished)
        {
            _inner = inner;
            _finished = finished;
        }

        public async Task<int> SaveChanges(CancellationToken cancellationToken)
        {
            try
            {
                return await _inner.SaveChanges(cancellationToken);
            }
            finally
            {
                _finished.Release();
            }
        }
    }
}
