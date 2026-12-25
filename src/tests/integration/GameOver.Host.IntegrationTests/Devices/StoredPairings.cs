using System.Security.Cryptography;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Domain.Pairing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Devices;

internal static class StoredPairings
{
    private const string OsVersion = "Windows 11";
    private const string ClientVersion = "1.2.3";

    private static readonly Lazy<string> _publicKey = new(() =>
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    });

    public static string PublicKey => _publicKey.Value;

    public static PairingRequest Create(
        string code,
        DateTimeOffset startedAt,
        string osVersion = OsVersion,
        string clientVersion = ClientVersion
    ) =>
        PairingRequest
            .Start(UserCode.From(code), PublicKey, osVersion, clientVersion, startedAt)
            .Value.ShouldBeOfType<PairingRequest>();

    public static PairingRequest Claimed(
        string code,
        DateTimeOffset claimedAt,
        string osVersion = OsVersion,
        string clientVersion = ClientVersion,
        string deviceName = "PC"
    )
    {
        var pairing = Create(code, claimedAt.AddMinutes(-1), osVersion, clientVersion);
        return pairing
            .Claim(Guid.NewGuid(), Guid.NewGuid(), deviceName, Guid.NewGuid(), claimedAt)
            .Value.ShouldBeOfType<PairingRequest>();
    }

    public static PairingRequest Abandoned(string code, DateTimeOffset abandonedAt)
    {
        var pairing = Claimed(code, abandonedAt.AddMinutes(-20));
        return pairing.Abandon(abandonedAt).Value.ShouldBeOfType<PairingRequest>();
    }

    public static async Task Save(IServiceProvider services, params PairingRequest[] pairings)
    {
        await using var scope = services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<PairingRequest>>();
        foreach (var pairing in pairings)
            repository.Add(pairing);
        await Commit(scope);
    }

    public static async Task DropTable(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand("DROP TABLE devices.pairings", connection);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    public static async Task Commit(AsyncServiceScope scope) =>
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key).SaveChanges(Cancellation);

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;
}
