using GameOver.Windows.Application.Accounting;

namespace GameOver.Windows.IntegrationTests.Accounting;

// NSubstitute cannot proxy the internal interface.
internal sealed class FakeUsageMeter : IUsageMeter
{
    private static readonly UsageReading _notCounting = new(AccountingStatus.NotCounting, null, null);

    public UsageReading Next { get; set; } = _notCounting;

    public int Resets { get; private set; }

    public UsageReading Measure(IReadOnlySet<string> controlledSids) =>
        Next.Sid is { } sid && !controlledSids.Contains(sid) ? _notCounting : Next;

    public void Reset() => Resets++;
}
