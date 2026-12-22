using System.Net;
using System.Text.Json.Nodes;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Devices;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Shared.Contracts.Devices;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Devices;

// Requests of a parent against the pairing endpoints, and reads of the stored pairing, for the preview, confirm, and
// attempt limit tests.
internal static class PairingApi
{
    public const string Previews = "/api/v1/devices/pairings/preview";
    public const string Pairings = "/api/v1/devices/pairings";
    public const string CodeErrorText = "The code is invalid, expired, or already used.";
    public const string UnknownCode = "BBBBBBBB";
    public const string DeviceName = "Misha's PC";

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    // Creating a family needs a parent with a verified email.
    public static PairingTestHost UseVerifiedParents(PairingTestHost host)
    {
        host.Issuer.EmailVerified = true;
        host.Issuer.Email = "parent@example.test";
        host.Issuer.GivenName = "parent";
        return host;
    }

    public static FakeMachineIdentityProvider Provider(PairingTestHost host) =>
        (FakeMachineIdentityProvider)host.Factory.Services.GetRequiredService<IMachineIdentities>();

    // Starts a pairing as a PC from a network of its own, so the start limit of one test never affects another.
    public static async Task<StartedPairing> Start(PairingTestHost host)
    {
        var address = $"10.{Random.Shared.Next(1, 255)}.{Random.Shared.Next(1, 255)}.{Random.Shared.Next(1, 255)}";
        using var response = await host.Start(address);
        var body = await PairingTestHost.ReadBody(response);
        return new StartedPairing(body["pairingId"]!.GetValue<Guid>(), body["userCode"]!.GetValue<string>());
    }

    public static HttpRequestMessage PreviewRequest(Guid familyId, string code) =>
        new(HttpMethod.Post, Previews) { Content = JsonContent.Create(new PairingPreviewRequest(familyId, code)) };

    public static HttpRequestMessage ConfirmRequest(Guid familyId, string code, string name = DeviceName) =>
        new(HttpMethod.Post, Pairings)
        {
            Content = JsonContent.Create(new ConfirmPairingRequest(familyId, code, name)),
        };

    public static Task<HttpResponseMessage> Preview(
        PairingTestHost host,
        TestParent parent,
        Guid familyId,
        string code
    ) => host.Send(PreviewRequest(familyId, code), parent.Token);

    public static Task<HttpResponseMessage> Confirm(
        PairingTestHost host,
        TestParent parent,
        Guid familyId,
        string code,
        string name = DeviceName
    ) => host.Send(ConfirmRequest(familyId, code, name), parent.Token);

    public static async Task<JsonObject> Poll(PairingTestHost host, Guid pairingId)
    {
        using var response = await host.Client.GetAsync($"{PairingTestHost.Requests}/{pairingId}", Cancellation);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(Cancellation);
        return body.ShouldNotBeNull();
    }

    public static async Task<string> PollStatus(PairingTestHost host, Guid pairingId)
    {
        var body = await Poll(host, pairingId);
        return body["status"]!.GetValue<string>();
    }

    public static async Task<JsonObject> ReadJson(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(Cancellation);
        return body.ShouldNotBeNull();
    }

    // The response without the per-request trace ID, so bodies of different requests can be compared byte for byte.
    public static async Task<string> BodyWithoutTraceId(HttpResponseMessage response)
    {
        var body = await ReadJson(response);
        body.Remove("traceId");
        return body.ToJsonString();
    }

    public static async Task<string[]> UserCodeErrors(HttpResponseMessage response)
    {
        var body = await ReadJson(response);
        return [.. body["errors"]!["userCode"]!.AsArray().Select(error => error!.GetValue<string>())];
    }

    public static async Task<StoredPairing> Stored(PairingTestHost host, Guid pairingId)
    {
        await using var connection = new NpgsqlConnection(host.Database.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand(
            """
            SELECT device_id, completion_attempts, abandoned_at, completed_at, device_name,
                   (SELECT count(*) FROM devices.devices d WHERE d.id = p.device_id)
            FROM devices.pairings p WHERE p.id = @id
            """,
            connection
        );
        command.Parameters.AddWithValue("id", pairingId);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        var hasRow = await reader.ReadAsync(Cancellation);
        hasRow.ShouldBeTrue();
        return new StoredPairing(
            reader.GetFieldValue<Guid?>(0),
            reader.GetInt32(1),
            !reader.IsDBNull(2),
            !reader.IsDBNull(3),
            reader.IsDBNull(4) ? null : reader.GetString(4),
            reader.GetInt64(5)
        );
    }

    public static async Task Execute(PairingTestHost host, string sql, Guid pairingId)
    {
        await using var connection = new NpgsqlConnection(host.Database.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", pairingId);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    public static async Task<long> CountDevices(PairingTestHost host, Guid familyId)
    {
        await using var connection = new NpgsqlConnection(host.Database.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM devices.devices WHERE family_id = @id",
            connection
        );
        command.Parameters.AddWithValue("id", familyId);
        var count = await command.ExecuteScalarAsync(Cancellation);
        return count.ShouldBeOfType<long>();
    }
}

internal sealed record StartedPairing(Guid Id, string Code);

internal sealed record StoredPairing(
    Guid? DeviceId,
    int Attempts,
    bool IsAbandoned,
    bool IsCompleted,
    string? DeviceName,
    long DeviceRows
);
