using System.Net;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;

namespace GameOver.Server.E2ETests.Scenarios;

internal static class DeviceAccountSteps
{
    public static object Account(string sid, string displayName) =>
        new
        {
            sid,
            displayName,
            isAdmin = false,
        };

    public static async Task<ApiReply> Report(
        PairedPc paired,
        object[] accounts,
        CancellationToken cancellationToken
    )
    {
        var token = await paired.Pc.AccessToken(cancellationToken);
        return await E2EStack.Api.Put(ApiPaths.CurrentDeviceAccounts, token, new { accounts }, cancellationToken);
    }

    public static async Task<ApiReply> Map(
        FamilyOwner caller,
        PairedPc paired,
        Guid accountId,
        Guid? childId,
        CancellationToken cancellationToken
    )
    {
        var token = await caller.Parent.AccessToken(cancellationToken);
        var path = ApiPaths.DeviceAccount(paired.DeviceId, accountId);
        return await E2EStack.Api.Put(path, token, new { childId }, cancellationToken);
    }

    public static async Task<DeviceAccountResponse[]> List(
        FamilyOwner caller,
        PairedPc paired,
        CancellationToken cancellationToken
    )
    {
        var token = await caller.Parent.AccessToken(cancellationToken);
        var path = ApiPaths.DeviceAccounts(paired.DeviceId);
        var reply = await E2EStack.Api.Get(path, token, cancellationToken);
        return reply.Require(HttpStatusCode.OK, $"GET {path}").Read<DeviceAccountResponse[]>();
    }
}
