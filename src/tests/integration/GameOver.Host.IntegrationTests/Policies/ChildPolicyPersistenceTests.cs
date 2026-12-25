using System.Text.Json.Nodes;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Policies.Application;
using GameOver.Policies.Application.Limits;
using GameOver.Policies.Domain.Limits;
using GameOver.Shared.Policy.Limits;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Policies;

public sealed class ChildPolicyPersistenceTests
{
    private static readonly DateTimeOffset _now = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly DailyLimits _mixed = DailyLimits.Create(null, 0, 1440, 60, 90, 120, 180);
    private GameOverFactory? _factory;
    private string _connectionString = string.Empty;
    private Guid _familyId;
    private Guid _childId;

    [OneTimeSetUp]
    public async Task CreateHost()
    {
        var database = await MigratedDatabase.Create();
        _connectionString = database.ConnectionString;
        _factory = new GameOverFactory(_connectionString);
    }

    [OneTimeTearDown]
    public async Task DisposeHost()
    {
        if (_factory is not null)
            await _factory.DisposeAsync();
    }

    [SetUp]
    public void SetUp()
    {
        _familyId = Guid.NewGuid();
        _childId = Guid.NewGuid();
    }

    [Test]
    public async Task Commit_StoresPolicyAndVersion_WhenPolicyIsNew()
    {
        // Arrange
        var deviceId = Guid.NewGuid();
        var parentId = Guid.NewGuid();

        // Act
        await Store(_mixed, [new(deviceId, _mixed)], parentId);

        // Assert
        var stored = await StoredPolicies.Find(Services, _familyId, _childId);
        var policy = stored.ShouldNotBeNull();
        policy.Version.ShouldBe(1);
        policy.Shared.ShouldBe(_mixed);
        policy.Devices.ShouldBe([new(deviceId, _mixed)]);
        await AssertStoredVersion(deviceId, parentId);
    }

    [Test]
    public async Task Commit_ReturnsConflict_WhenPolicyWasChangedInBetween()
    {
        // Arrange
        await Store(_mixed, []);
        await using var first = FamilyScopes.CreateForParent(Services, _familyId);
        await using var second = FamilyScopes.CreateForParent(Services, _familyId);
        var firstPolicy = await Load(first);
        var secondPolicy = await Load(second);
        await Change(first, firstPolicy, 10);

        // Act
        var result = await Change(second, secondPolicy, 20);

        // Assert
        result.Value.ShouldBeOfType<ConflictError>();
        var versions = await StoredPolicies.Versions(Services, _familyId, _childId);
        versions.Select(version => version.Version).ShouldBe([1, 2]);
        versions[1].Shared.ShouldBe(EveryDay(10));
    }

    [Test]
    public async Task Commit_ReturnsConflict_WhenChildAlreadyHasPolicy()
    {
        // Arrange
        await using var first = FamilyScopes.CreateForParent(Services, _familyId);
        await using var second = FamilyScopes.CreateForParent(Services, _familyId);
        var firstPolicy = await Load(first);
        var secondPolicy = await Load(second);
        await Change(first, firstPolicy, 10);

        // Act
        var result = await Change(second, secondPolicy, 20);

        // Assert
        result.Value.ShouldBeOfType<ConflictError>();
        var versions = await StoredPolicies.Versions(Services, _familyId, _childId);
        versions.ShouldHaveSingleItem().Shared.ShouldBe(EveryDay(10));
    }

    [Test]
    public async Task Commit_KeepsNoFailedChange_WhenConflictWasReported()
    {
        // Arrange
        await Store(_mixed, []);
        await using var first = FamilyScopes.CreateForParent(Services, _familyId);
        await using var second = FamilyScopes.CreateForParent(Services, _familyId);
        var firstPolicy = await Load(first);
        var secondPolicy = await Load(second);
        await Change(first, firstPolicy, 10);
        await Change(second, secondPolicy, 20);

        // Act
        var result = await Change(second, await Load(second), 30);

        // Assert
        result.Value.ShouldBeOfType<ChangesCommitted>();
        var versions = await StoredPolicies.Versions(Services, _familyId, _childId);
        versions.Select(version => version.Shared).ShouldBe([_mixed, EveryDay(10), EveryDay(30)]);
    }

    [Test]
    public async Task Migration_WritesWeekdayNames_WhenPolicyIsStored()
    {
        // Arrange
        var deviceId = Guid.NewGuid();

        // Act
        await Store(_mixed, [new(deviceId, _mixed)]);

        // Assert
        const string Limits = """
            {"monday":null,"tuesday":0,"wednesday":1440,"thursday":60,"friday":90,"saturday":120,"sunday":180}
            """;
        var shared = await ReadJson("shared_limits");
        var devices = await ReadJson("device_limits");
        JsonNode.DeepEquals(shared, JsonNode.Parse(Limits)).ShouldBeTrue(shared?.ToJsonString());
        var expected = JsonNode.Parse($$"""[{"deviceId":"{{deviceId}}","limits":{{Limits}}}]""");
        JsonNode.DeepEquals(devices, expected).ShouldBeTrue(devices?.ToJsonString());
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private IServiceProvider Services => _factory.ShouldNotBeNull().Services;

    private static DailyLimits EveryDay(int minutes) =>
        DailyLimits.Create(minutes, minutes, minutes, minutes, minutes, minutes, minutes);

    private async Task AssertStoredVersion(Guid deviceId, Guid parentId)
    {
        var versions = await StoredPolicies.Versions(Services, _familyId, _childId);
        var version = versions.ShouldHaveSingleItem();
        version.Shared.ShouldBe(_mixed);
        version.Devices.ShouldBe([new(deviceId, _mixed)]);
        version.ChangedAt.ShouldBe(_now);
        version.ChangedBy.ShouldBe(parentId);
        version.Reason.ShouldBe(PolicyChangeReason.ParentEdit);
    }

    private async Task Store(DailyLimits shared, IReadOnlyList<DeviceLimits> devices, Guid? parentId = null)
    {
        await using var scope = FamilyScopes.CreateForParent(Services, _familyId);
        var policy = await Load(scope);
        await Commit(scope, policy, policy.Replace(shared, devices, parentId ?? Guid.NewGuid(), _now));
    }

    private async Task<ChildPolicy> Load(AsyncServiceScope scope)
    {
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<ChildPolicy>>();
        var stored = await repository.FirstOrDefault(new PolicyOfChild(_familyId, _childId), Cancellation);
        return stored ?? ChildPolicy.Create(_familyId, _childId);
    }

    private static Task<CommitResult> Change(AsyncServiceScope scope, ChildPolicy policy, int minutes) =>
        Commit(scope, policy, policy.Replace(EveryDay(minutes), [], Guid.NewGuid(), _now));

    private static Task<CommitResult> Commit(AsyncServiceScope scope, ChildPolicy policy, PolicyChangeResult change)
    {
        var version = change.Value.ShouldBeOfType<ChildPolicyVersion>();
        if (version.Version == 1)
            scope.ServiceProvider.GetRequiredService<IRepository<ChildPolicy>>().Add(policy);

        scope.ServiceProvider.GetRequiredService<IRepository<ChildPolicyVersion>>().Add(version);
        return scope.ServiceProvider.GetRequiredKeyedService<IModuleCommits>(PoliciesModule.Key).Commit(Cancellation);
    }

    private async Task<JsonNode?> ReadJson(string column)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand(
            $"SELECT {column}::text FROM policies.child_policies WHERE child_id = @child",
            connection
        );
        command.Parameters.AddWithValue("child", _childId);
        var value = await command.ExecuteScalarAsync(Cancellation);
        return JsonNode.Parse(value.ShouldBeOfType<string>());
    }
}
