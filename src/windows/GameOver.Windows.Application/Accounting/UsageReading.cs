namespace GameOver.Windows.Application.Accounting;

internal closed record UsageReading;

// A null gap means that this step does not continue the previous one.
internal sealed record Counting(string Sid, TimeSpan? Gap) : UsageReading;

internal sealed record NotCounting : UsageReading;

internal sealed record SessionsUnknown : UsageReading;
