namespace GameOver.Windows.Application.Accounting;

internal interface IUsageMeter
{
    UsageReading Measure(IReadOnlySet<string> controlledSids);

    // The next reading does not continue the previous one.
    void Reset();
}
