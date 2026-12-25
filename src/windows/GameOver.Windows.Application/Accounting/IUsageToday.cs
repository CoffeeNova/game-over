namespace GameOver.Windows.Application.Accounting;

internal interface IUsageToday
{
    Task<UsageTodayResult> Get(string sid, CancellationToken cancellationToken);
}
