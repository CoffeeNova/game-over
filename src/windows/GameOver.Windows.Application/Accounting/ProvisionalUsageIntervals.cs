using Ardalis.Specification;
using GameOver.Windows.Domain.Accounting;

namespace GameOver.Windows.Application.Accounting;

internal sealed class ProvisionalUsageIntervals : Specification<UsageInterval>
{
    public ProvisionalUsageIntervals(Guid runId)
    {
        Query.Where(interval => interval.ProvisionalRun == runId);
    }
}
