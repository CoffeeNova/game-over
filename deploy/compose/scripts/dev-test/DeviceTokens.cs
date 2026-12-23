using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

internal sealed record DeviceToken(string AccessToken, DateTimeOffset ExpiresAt);

// The JWT profile grant of a paired PC. There is no refresh token: a renewal is a new assertion.
internal static class DeviceTokens
{
    private const string GrantType = "urn:ietf:params:oauth:grant-type:jwt-bearer";
    private static readonly TimeSpan AssertionLifetime = TimeSpan.FromMinutes(5);

    public static async Task<DeviceToken> Request(TestDevice device, CancellationToken cancellationToken)
    {
        var endpoint = LocalEndpoint(device.TokenEndpoint!);
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = GrantType,
            ["assertion"] = Assertion(device),
            ["scope"] = string.Join(' ', device.Scopes!),
        };
        using var http = LocalHttp.Create(ZitadelUsers.Url);
        using var content = new FormUrlEncodedContent(form);
        var reply = await http.Send(HttpMethod.Post, endpoint, content, cancellationToken);
        var body = reply.Require("Requesting the PC token");
        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(body["expires_in"]!.Integer());
        return new DeviceToken(body.Text("access_token"), expiresAt);
    }

    // The endpoint comes from the API, and the assertion must not leave this machine.
    private static string LocalEndpoint(string address)
    {
        var endpoint = new Uri(address);
        return endpoint.GetLeftPart(UriPartial.Authority) == ZitadelUsers.Url
            ? endpoint.PathAndQuery
            : throw new ScriptFailure($"The API returned a token endpoint outside {ZitadelUsers.Url}.");
    }

    private static string Assertion(TestDevice device)
    {
        var now = DateTimeOffset.UtcNow;
        var header = new JsonObject
        {
            ["alg"] = "RS256",
            ["typ"] = "JWT",
            ["kid"] = device.KeyId,
        };
        var claims = new JsonObject
        {
            ["iss"] = device.Subject,
            ["sub"] = device.Subject,
            ["aud"] = device.AssertionAudience,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = (now + AssertionLifetime).ToUnixTimeSeconds(),
            ["jti"] = Guid.NewGuid().ToString(),
        };
        var content = $"{Encode(header)}.{Encode(claims)}";
        return $"{content}.{Sign(content, device.PrivateKeyPem)}";
    }

    private static string Encode(JsonObject part) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(part.ToJsonString()));

    private static string Sign(string content, string privateKeyPem)
    {
        using var key = RSA.Create();
        key.ImportFromPem(privateKeyPem);
        var signature = key.SignData(
            Encoding.ASCII.GetBytes(content),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        return Base64Url.EncodeToString(signature);
    }
}
