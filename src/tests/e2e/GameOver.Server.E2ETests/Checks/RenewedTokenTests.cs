using GameOver.Server.E2ETests.Parents;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Server.E2ETests.Checks;

public sealed class RenewedTokenTests
{
    private int _renewals;

    [SetUp]
    public void SetUp()
    {
        _renewals = 0;
    }

    [Test]
    public async Task Get_ReturnsSameToken_WhenTokenIsYoung()
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var token = new RenewedToken("first", clock, Renew);
        clock.Advance(TimeSpan.FromMinutes(9));

        // Act
        var current = await token.Get(CancellationToken.None);

        // Assert
        current.ShouldBe("first");
        _renewals.ShouldBe(0);
    }

    [Test]
    public async Task Get_RenewsToken_WhenTokenIsTenMinutesOld()
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var token = new RenewedToken("first", clock, Renew);
        clock.Advance(TimeSpan.FromMinutes(10));

        // Act
        var current = await token.Get(CancellationToken.None);
        var next = await token.Get(CancellationToken.None);

        // Assert
        current.ShouldBe("renewed");
        next.ShouldBe("renewed");
        _renewals.ShouldBe(1);
    }

    private Task<string> Renew(CancellationToken cancellationToken)
    {
        _renewals++;
        return Task.FromResult("renewed");
    }
}
