using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Application.Devices.Models;
using GameOver.Identity.Application.Devices.Specifications;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Devices;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

public sealed class DeviceIdentityByProviderAccountTests
{
    private const string InsertSql = """
        INSERT INTO identity.device_identities
            (device_id, family_id, public_key, issuer, subject, key_id, status, created_at)
        VALUES (@id, @family, 'key', @issuer, @subject, 'key-1', 'Active', now())
        """;

    private MigratedDatabase _database = null!;
    private GameOverFactory _factory = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [SetUp]
    public async Task SetUp()
    {
        _database = await MigratedDatabase.Create();
        _factory = new GameOverFactory(_database.ConnectionString, _ => { });
    }

    [TearDown]
    public async Task TearDown() => await _factory.DisposeAsync();

    [Test]
    public async Task FirstOrDefault_ReturnsRowOfSameIssuerAndSubject_WhenTwoIssuersShareSubject()
    {
        // Arrange
        var first = await Insert("https://issuer-a.test", "shared-subject");
        var second = await Insert("https://issuer-b.test", "shared-subject");

        // Act
        var found = await Find(new ProviderAccount("https://issuer-b.test", "shared-subject"));

        // Assert
        found.ShouldNotBeNull();
        found.DeviceId.ShouldBe(second.DeviceId);
        found.DeviceId.ShouldNotBe(first.DeviceId);
        found.FamilyId.ShouldBe(second.FamilyId);
        found.Status.ShouldBe(DeviceIdentityStatus.Active);
    }

    [Test]
    public async Task FirstOrDefault_ReturnsNull_WhenIssuerDiffers()
    {
        // Arrange
        await Insert("https://issuer-a.test", "subject-1");

        // Act
        var found = await Find(new ProviderAccount("https://issuer-b.test", "subject-1"));

        // Assert
        found.ShouldBeNull();
    }

    private async Task<RegisteredDevice?> Find(ProviderAccount account)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IReadRepository<DeviceIdentity>>();
        return await identities.FirstOrDefault(new DeviceIdentityByProviderAccount(account), Cancellation);
    }

    private async Task<(Guid DeviceId, Guid FamilyId)> Insert(string issuer, string subject)
    {
        var ids = (DeviceId: Guid.NewGuid(), FamilyId: Guid.NewGuid());
        await using var connection = new NpgsqlConnection(_database.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand(InsertSql, connection);
        command.Parameters.AddWithValue("id", ids.DeviceId);
        command.Parameters.AddWithValue("family", ids.FamilyId);
        command.Parameters.AddWithValue("issuer", issuer);
        command.Parameters.AddWithValue("subject", subject);
        await command.ExecuteNonQueryAsync(Cancellation);
        return ids;
    }
}
