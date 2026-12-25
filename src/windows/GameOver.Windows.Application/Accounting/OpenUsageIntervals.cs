using Ardalis.Specification;
using GameOver.Windows.Domain.Accounting;

namespace GameOver.Windows.Application.Accounting;

internal sealed class OpenUsageIntervals : Specification<UsageInterval>
{
    public OpenUsageIntervals()
    {
        Query.Where(interval => !interval.IsClosed);
    }
}
