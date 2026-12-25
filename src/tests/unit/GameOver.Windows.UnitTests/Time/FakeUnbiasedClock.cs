using GameOver.Windows.Application.Time;

namespace GameOver.Windows.UnitTests.Time;

internal sealed class FakeUnbiasedClock : IUnbiasedClock
{
    public TimeSpan Elapsed { get; private set; } = TimeSpan.FromHours(1);

    public void Advance(TimeSpan by) => Elapsed += by;
}
