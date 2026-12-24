using System.Buffers.Text;
using System.Text.Json;

namespace GameOver.Server.E2ETests.Devices;

internal static class AccessTokenClaims
{
    public static JsonElement Read(string accessToken) =>
        JsonElement.Parse(Base64Url.DecodeFromChars(accessToken.Split('.')[1]));

    public static IReadOnlyList<string?> ReadAudiences(string accessToken)
    {
        var audience = Read(accessToken).GetProperty("aud");
        return audience.ValueKind == JsonValueKind.Array
            ? [.. audience.EnumerateArray().Select(item => item.GetString())]
            : [audience.GetString()];
    }
}
