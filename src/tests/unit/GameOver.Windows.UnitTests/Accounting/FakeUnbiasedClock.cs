using GameOver.Windows.Application.Accounting;

namespace GameOver.Windows.UnitTests.Accounting;

internal sealed class FakeUnbiasedClock : IUnbiasedClock
{
    public TimeSpan Elapsed { get; private set; } = TimeSpan.FromHours(1);

    public void Advance(TimeSpan by) => Elapsed += by;
}
