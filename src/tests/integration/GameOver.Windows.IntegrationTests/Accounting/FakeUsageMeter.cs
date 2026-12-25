using GameOver.Windows.Application.Accounting;

namespace GameOver.Windows.IntegrationTests.Accounting;

// NSubstitute cannot proxy the internal interface.
internal sealed class FakeUsageMeter : IUsageMeter
{
    private static readonly UsageReading _notCounting = new NotCounting();

    public UsageReading Next { get; set; } = _notCounting;

    public int Resets { get; private set; }

    public UsageReading Measure(IReadOnlySet<string> controlledSids) =>
        Next is Counting counting && !controlledSids.Contains(counting.Sid) ? _notCounting : Next;

    public void Reset() => Resets++;
}
