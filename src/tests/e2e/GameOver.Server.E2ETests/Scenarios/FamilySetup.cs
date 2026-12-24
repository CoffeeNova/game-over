using System.Net;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;

namespace GameOver.Server.E2ETests.Scenarios;

internal static class FamilySetup
{
    public static async Task<ParentResponse> CreateParentAccount(
        ApiClient api,
        string accessToken,
        CancellationToken cancellationToken
    )
    {
        var reply = await api.Post(ApiPaths.Parents, accessToken, null, cancellationToken);
        if (reply.Status == HttpStatusCode.Unauthorized)
            throw TokenRefused();
        return reply.Require(HttpStatusCode.Created, "Creating a parent account").Read<ParentResponse>();
    }

    public static async Task<Guid> CreateFamily(ApiClient api, string accessToken, CancellationToken cancellationToken)
    {
        var body = new { name = "Smith", timeZone = "Europe/Berlin" };
        var reply = await api.Post(ApiPaths.Families, accessToken, body, cancellationToken);
        return reply.Require(HttpStatusCode.Created, "Creating a family").Read<FamilyResponse>().Id;
    }

    public static async Task<Guid> AddChild(
        ApiClient api,
        FamilyOwner owner,
        string displayName,
        CancellationToken cancellationToken
    )
    {
        var token = await owner.Parent.AccessToken(cancellationToken);
        var body = new { displayName, avatar = "fox" };
        var reply = await api.Post(ApiPaths.Children(owner.FamilyId), token, body, cancellationToken);
        return reply.Require(HttpStatusCode.Created, "Adding a child").Read<ChildProfileResponse>().Id;
    }

    public static async Task<ApiReply> Confirm(
        ApiClient api,
        FamilyOwner owner,
        string userCode,
        string name,
        CancellationToken cancellationToken
    )
    {
        var token = await owner.Parent.AccessToken(cancellationToken);
        var body = new
        {
            familyId = owner.FamilyId,
            userCode,
            name,
        };
        return await api.Post(ApiPaths.Pairings, token, body, cancellationToken);
    }

    public static async Task<ApiReply> Preview(
        ApiClient api,
        FamilyOwner owner,
        string userCode,
        CancellationToken cancellationToken
    )
    {
        var token = await owner.Parent.AccessToken(cancellationToken);
        var body = new { familyId = owner.FamilyId, userCode };
        return await api.Post(ApiPaths.PairingPreview, token, body, cancellationToken);
    }

    private static InvalidOperationException TokenRefused() =>
        new("The API refused a new parent token. Run the bootstrap's apply command, then recreate the api service.");
}
