using System.Text.Json.Nodes;
using GameOver.Devices.Domain.Accounts;
using GameOver.Host.IntegrationTests.Identity;

namespace GameOver.Host.IntegrationTests.Devices;

internal static class AccountApi
{
    public const string ReportPath = "/api/v1/devices/me/accounts";

    public static string DevicesPath(Guid familyId) => $"/api/v1/families/{familyId}/devices";

    public static string AccountsPath(Guid deviceId) => $"/api/v1/devices/{deviceId}/accounts";

    public static JsonObject Account(string sid, string? name = "Masha", bool isAdmin = false) =>
        new()
        {
            ["sid"] = sid,
            ["displayName"] = name,
            ["isAdmin"] = isAdmin,
        };

    public static Task<HttpResponseMessage> Report(TokenTestHost host, string token, params JsonNode?[] accounts) =>
        host.Send(ReportRequest(accounts), token);

    public static HttpRequestMessage MapRequest(DeviceAccount account, Guid? childId) =>
        new(HttpMethod.Put, $"{AccountsPath(account.DeviceId)}/{account.Id}")
        {
            Content = JsonContent.Create(new { childId }),
        };

    public static HttpRequestMessage ReportRequest(params JsonNode?[] accounts) =>
        new(HttpMethod.Put, ReportPath)
        {
            Content = JsonContent.Create(new JsonObject { ["accounts"] = new JsonArray(accounts) }),
        };
}
