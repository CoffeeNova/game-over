using Ardalis.Specification;
using GameOver.Windows.Domain.Accounting;

namespace GameOver.Windows.Application.Accounting;

// EF Core does not translate DateTimeOffset comparisons for SQLite, so the day is applied to the result.
internal sealed class AccountUsageIntervals : Specification<UsageInterval>
{
    public AccountUsageIntervals(string sid)
    {
        Query.Where(interval => interval.Sid == sid).AsNoTracking();
    }
}
