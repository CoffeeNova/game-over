using Ardalis.Specification;
using GameOver.Windows.Domain.Accounting;

namespace GameOver.Windows.Application.Accounting;

// SQLite cannot compare the time columns, so the day is applied to the result.
internal sealed class AccountUsageIntervals : Specification<UsageInterval>
{
    public AccountUsageIntervals(string sid)
    {
        Query.Where(interval => interval.Sid == sid);
    }
}
