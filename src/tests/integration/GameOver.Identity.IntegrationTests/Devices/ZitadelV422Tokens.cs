using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Identity.IntegrationTests.Devices;

// Payload shapes taken from tokens observed on 2026-12-13 from Zitadel v4.22.0 in the dev compose (JWT profile grant
// with the scopes of DeviceIdentityModel). The volatile values (iat, exp, jti, at_hash) are synthetic. When a Zitadel
// upgrade changes the token shape, add new payloads next to these.
internal static class ZitadelV422Tokens
{
    public const string DeviceId = "e371975e-4d71-462d-9d0a-a64296d2533f";
    public const string FamilyId = "86effccf-3aa3-4be2-96f0-19a36b43f8cf";
    public const string FamilyIdBase64 = "ODZlZmZjY2YtM2FhMy00YmUyLTk2ZjAtMTlhMzZiNDNmOGNm";

    public const string AccessTokenPayload = """
        {
          "iss": "http://localhost:8080",
          "sub": "e371975e-4d71-462d-9d0a-a64296d2533f",
          "aud": ["403699162316537860"],
          "client_id": "e371975e-4d71-462d-9d0a-a64296d2533f",
          "iat": 1781352000,
          "nbf": 1781352000,
          "exp": 1781352900,
          "jti": "V2_374012345678901234-at_374012345678901235",
          "urn:zitadel:iam:user:metadata": {
            "family_id": "ODZlZmZjY2YtM2FhMy00YmUyLTk2ZjAtMTlhMzZiNDNmOGNm"
          }
        }
        """;

    public const string IdTokenPayload = """
        {
          "iss": "http://localhost:8080",
          "sub": "e371975e-4d71-462d-9d0a-a64296d2533f",
          "aud": ["403699162316537860", "e371975e-4d71-462d-9d0a-a64296d2533f"],
          "azp": "e371975e-4d71-462d-9d0a-a64296d2533f",
          "client_id": "e371975e-4d71-462d-9d0a-a64296d2533f",
          "at_hash": "kPLvQ3m1xRz0yHqk9c2uBA",
          "auth_time": 1781352000,
          "iat": 1781352000,
          "exp": 1781352000,
          "urn:zitadel:iam:user:metadata": {
            "family_id": "ODZlZmZjY2YtM2FhMy00YmUyLTk2ZjAtMTlhMzZiNDNmOGNm"
          }
        }
        """;

    public static IReadOnlyList<Claim> Claims(string payloadJson)
    {
        var header = Base64UrlEncoder.Encode("""{"alg":"none"}""");
        var token = new JsonWebToken($"{header}.{Base64UrlEncoder.Encode(payloadJson)}.");
        return [.. token.Claims];
    }
}
