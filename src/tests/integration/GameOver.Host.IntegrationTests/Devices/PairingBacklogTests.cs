using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application.Pairing.CompensatePairings;
using GameOver.Devices.Domain.Pairing;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

// Each test counts rows of one state only, so both can share one database.
public sealed class PairingBacklogTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
    private GameOverFactory? _factory;

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        _factory = new GameOverFactory(database.ConnectionString);
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        if (_factory is not null)
            await _factory.DisposeAsync();
    }

    [Test]
    public async Task LapsedClaimsByAge_FindsCountAndOldest_WhenClaimsLapsed()
    {
        // Arrange
        await Save(
            Claimed("BCDFGHJB", _now.AddHours(-1)),
            Claimed("BCDFGHJC", _now.AddHours(-3)),
            Claimed("BCDFGHJD", _now.AddMinutes(-1))
        );

        // Act
        var (count, oldest) = await Read(new LapsedClaimsByAge(_now));

        // Assert
        count.ShouldBe(2);
        oldest.ShouldBe(_now.AddHours(-3));
    }

    [Test]
    public async Task AbandonedPairingsByAge_FindsCountAndOldest_WhenIdentitiesAreNotReleased()
    {
        // Arrange
        var released = Abandoned("BCDFGHJF", _now.AddHours(-4));
        released.ReleaseIdentity(_now).Value.ShouldBeOfType<PairingRequest>();
        await Save(
            Abandoned("BCDFGHJG", _now.AddHours(-1)),
            Abandoned("BCDFGHJH", _now.AddHours(-3)),
            Abandoned("BCDFGHJJ", _now.AddMinutes(-1)),
            released
        );

        // Act
        var (count, oldest) = await Read(new AbandonedPairingsByAge(_now));

        // Assert
        count.ShouldBe(2);
        oldest.ShouldBe(_now.AddHours(-3));
    }

    private static PairingRequest Claimed(string code, DateTimeOffset claimedAt)
    {
        var pairing = StoredPairings.Create(code, claimedAt.AddMinutes(-1));
        pairing
            .Claim(Guid.NewGuid(), Guid.NewGuid(), "PC", Guid.NewGuid(), claimedAt)
            .Value.ShouldBeOfType<PairingRequest>();
        return pairing;
    }

    private static PairingRequest Abandoned(string code, DateTimeOffset abandonedAt)
    {
        var pairing = Claimed(code, abandonedAt.AddMinutes(-20));
        return pairing.Abandon(abandonedAt).Value.ShouldBeOfType<PairingRequest>();
    }

    private Task Save(params PairingRequest[] pairings) =>
        StoredPairings.Save(_factory.ShouldNotBeNull().Services, pairings);

    private async Task<(int Count, DateTimeOffset? Oldest)> Read(ISpecification<PairingRequest, DateTimeOffset?> byAge)
    {
        await using var scope = _factory.ShouldNotBeNull().Services.CreateAsyncScope();
        var reader = scope.ServiceProvider.GetRequiredService<IReadRepository<PairingRequest>>();
        var count = await reader.Count(byAge, CancellationToken);
        var oldest = await reader.FirstOrDefault(byAge, CancellationToken);
        return (count, oldest);
    }
}
