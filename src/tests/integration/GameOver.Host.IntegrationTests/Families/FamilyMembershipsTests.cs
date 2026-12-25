using GameOver.BuildingBlocks.Application.Callers;
using GameOver.Families.Application.Callers;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Families;

[TestFixture]
public sealed class FamilyMembershipsTests
{
    private const string UniqueViolation = "23505";

    private GameOverFactory _factory = null!;
    private string _connectionString = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        var migrated = await MigratedDatabase.Create();
        _factory = new GameOverFactory(migrated.ConnectionString);
        _connectionString = migrated.ConnectionString;
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _factory.DisposeAsync();

    [Test]
    public async Task ListFamilyIdsOfParent_ReturnsAllFamilies_WhenParentIsMemberOfTwoFamilies()
    {
        // Arrange
        var parentId = Guid.NewGuid();
        Guid[] families = [Guid.NewGuid(), Guid.NewGuid()];
        foreach (var familyId in families)
            await FamilyMemberDatabase.Add(_connectionString, familyId, parentId, CancellationToken);

        // Act
        var result = await List(parentId);

        // Assert
        result.ShouldBe(families, ignoreOrder: true);
    }

    [Test]
    public async Task ListFamilyIdsOfParent_ReturnsEmpty_WhenParentIsUnknown()
    {
        // Arrange
        await FamilyMemberDatabase.Add(_connectionString, Guid.NewGuid(), Guid.NewGuid(), CancellationToken);

        // Act
        var result = await List(Guid.NewGuid());

        // Assert
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task Migrate_CreatesUniqueMembership_WhenSameParentIsAddedTwice()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        await FamilyMemberDatabase.Add(_connectionString, familyId, parentId, CancellationToken);

        // Act
        var exception = await Should.ThrowAsync<PostgresException>(() =>
            FamilyMemberDatabase.Add(_connectionString, familyId, parentId, CancellationToken)
        );

        // Assert
        exception.SqlState.ShouldBe(UniqueViolation);
    }

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    // A new scope is anonymous, so a result here proves the memberships query opts out of the family scope.
    private async Task<IReadOnlyList<Guid>> List(Guid parentId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICallerContext>().Caller.ShouldBeOfType<AnonymousCaller>();
        var memberships = scope.ServiceProvider.GetRequiredService<IFamilyMemberships>();
        return await memberships.ListFamilyIdsOfParent(parentId, CancellationToken);
    }
}
