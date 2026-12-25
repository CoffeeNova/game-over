using System.Net;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Shared.Contracts.Families;

namespace GameOver.Host.IntegrationTests.Families;

internal static class FamilyApi
{
    public const string FamiliesPath = "/api/v1/families";

    public static async Task<(TestParent Owner, Guid FamilyId)> CreateFamily(TokenTestHost host)
    {
        var owner = await host.CreateParent();
        using var response = await PostFamily(host, owner, "Smith", "Europe/Berlin");
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var family = await Read<FamilyResponse>(response);
        return (owner, family.Id);
    }

    public static async Task<ChildProfileResponse> CreateChild(
        TokenTestHost host,
        TestParent owner,
        Guid familyId,
        string name = "Anna",
        string? avatar = "fox"
    )
    {
        using var response = await host.Send(PostChild(familyId, name, avatar), owner.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await Read<ChildProfileResponse>(response);
    }

    public static Task<HttpResponseMessage> DeleteChild(
        TokenTestHost host,
        TestParent owner,
        Guid familyId,
        Guid childId
    ) =>
        host.Send(
            new HttpRequestMessage(HttpMethod.Delete, $"{FamiliesPath}/{familyId}/children/{childId}"),
            owner.Token
        );

    public static Task<HttpResponseMessage> PostFamily(
        TokenTestHost host,
        TestParent parent,
        string name,
        string timeZone
    ) => host.Send(CreateRequest(name, timeZone), parent.Token);

    public static HttpRequestMessage CreateRequest(string name, string timeZone) =>
        new(HttpMethod.Post, FamiliesPath) { Content = JsonContent.Create(new CreateFamilyRequest(name, timeZone)) };

    public static HttpRequestMessage GetRequest(Guid familyId) => new(HttpMethod.Get, $"{FamiliesPath}/{familyId}");

    public static HttpRequestMessage PostChild(Guid familyId, string name = "Anna", string? avatar = "fox") =>
        new(HttpMethod.Post, $"{FamiliesPath}/{familyId}/children")
        {
            Content = JsonContent.Create(new ChildProfileRequest(name, avatar)),
        };

    public static async Task<T> Read<T>(HttpResponseMessage response)
        where T : class
    {
        var body = await response.Content.ReadFromJsonAsync<T>(TestContext.CurrentContext.CancellationToken);
        return body.ShouldNotBeNull();
    }
}
