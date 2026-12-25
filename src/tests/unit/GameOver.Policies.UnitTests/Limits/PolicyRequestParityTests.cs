using GameOver.Shared.Contracts.Policies;
using GameOver.Shared.Policy.Limits;

namespace GameOver.Policies.UnitTests.Limits;

public sealed class PolicyRequestParityTests
{
    [Test]
    public void MaxMinutes_MatchesEngineLimit_WhenRead()
    {
        // Act
        var maximum = typeof(LimitFields).GetField(nameof(LimitFields.MaxMinutes))!.GetRawConstantValue();

        // Assert
        maximum.ShouldBe(DailyLimits.MaxMinutes);
    }
}
