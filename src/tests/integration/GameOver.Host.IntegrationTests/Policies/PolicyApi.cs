using System.Net;
using System.Text.Json.Nodes;
using GameOver.Host.IntegrationTests.Devices;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;

namespace GameOver.Host.IntegrationTests.Policies;

internal static class PolicyApi
{
    private static readonly string[] _weekdays =
    [
        "monday",
        "tuesday",
        "wednesday",
        "thursday",
        "friday",
        "saturday",
        "sunday",
    ];

    public static string Path(Guid childId) => $"/api/v1/children/{childId}/policy";

    public static HttpRequestMessage Get(Guid childId) => new(HttpMethod.Get, Path(childId));

    public static HttpRequestMessage Put(Guid childId, string? ifMatch, JsonObject body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, Path(childId)) { Content = JsonContent.Create(body) };
        if (ifMatch is not null)
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        return request;
    }

    public static async Task<PolicyChild> CreateChild(TokenTestHost host)
    {
        var (owner, familyId) = await FamilyApi.CreateFamily(host);
        var child = await FamilyApi.CreateChild(host, owner, familyId);
        return new PolicyChild(owner, familyId, child.Id);
    }

    public static async Task<Guid> LinkDevice(TokenTestHost host, PolicyChild child)
    {
        var device = await RegisteredDevices.CreateAndSave(host.Factory.Services, child.FamilyId);
        var account = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1001");
        account.MapTo(child.ChildId);
        await StoredAccounts.Save(host.Factory.Services, account);
        return device.Id;
    }

    public static async Task<string> ReadTag(TokenTestHost host, TestParent owner, Guid childId)
    {
        using var response = await host.Send(Get(childId), owner.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return response.Headers.ETag.ShouldNotBeNull().Tag;
    }

    public static JsonObject Weekdays(int? everyDay) =>
        new(_weekdays.Select(day => KeyValuePair.Create(day, (JsonNode?)everyDay)));

    public static JsonObject Body(int? shared, params (Guid DeviceId, int? EveryDay)[] devices) =>
        new()
        {
            ["shared"] = Weekdays(shared),
            ["devices"] = new JsonArray([
                .. devices.Select(device => new JsonObject
                {
                    ["deviceId"] = device.DeviceId,
                    ["limits"] = Weekdays(device.EveryDay),
                }),
            ]),
        };
}
