using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

internal static class ZitadelUsers
{
    private const string UsersPath = "/v2/users";

    // The request takes no token: after Ctrl+C its answer still has to arrive, or nothing could delete the user.
    public static async Task<string> Create(int number, CancellationToken cancellationToken)
    {
        using var http = LocalHttp.Create(
            DevEnvironment.ZitadelUrl,
            await ZitadelTokens.LoginClient(cancellationToken)
        );
        using var content = LocalHttp.Json(NewUser(number));
        cancellationToken.ThrowIfCancellationRequested();
        var reply = await http.Send(HttpMethod.Post, $"{UsersPath}/human", content, CancellationToken.None);
        return reply.Require("Creating the user in Zitadel").Text("userId");
    }

    public static async Task Delete(IEnumerable<string> userIds, CancellationToken cancellationToken)
    {
        using var http = LocalHttp.Create(DevEnvironment.ZitadelUrl, await ZitadelTokens.Bootstrap(cancellationToken));
        foreach (var userId in userIds)
        {
            var path = $"{UsersPath}/{Uri.EscapeDataString(userId)}";
            var reply = await http.Send(HttpMethod.Delete, path, null, cancellationToken);
            // Deleted by an earlier run that failed later.
            if (reply.Status != HttpStatusCode.NotFound)
                reply.Require($"Deleting the user {userId} in Zitadel");
        }
    }

    private static JsonObject NewUser(int number)
    {
        var address = $"dev-test-{RandomNumberGenerator.GetHexString(8, lowercase: true)}@example.com";
        return new JsonObject
        {
            ["username"] = address,
            ["profile"] = new JsonObject { ["givenName"] = $"Tester{number}", ["familyName"] = "Manual" },
            ["email"] = new JsonObject { ["email"] = address, ["isVerified"] = true },
        };
    }
}
