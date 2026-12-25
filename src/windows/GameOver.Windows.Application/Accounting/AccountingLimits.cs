namespace GameOver.Windows.Application.Accounting;

internal static class AccountingLimits
{
    public static readonly TimeSpan MaximumStateAge = TimeSpan.FromMinutes(2);

    // A longer gap means that the service itself stalled or the PC slept.
    public static readonly TimeSpan MaximumGap = TimeSpan.FromSeconds(30);
}
