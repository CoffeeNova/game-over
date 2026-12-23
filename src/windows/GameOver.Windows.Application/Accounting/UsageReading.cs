namespace GameOver.Windows.Application.Accounting;

public enum AccountingStatus
{
    Counting,
    NotCounting,
    SessionsUnknown,
}

// Sid is the counting account. Gap is the time to add, null when this step does not continue the previous one.
internal sealed record UsageReading(AccountingStatus Status, string? Sid, TimeSpan? Gap);
