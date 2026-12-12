using System.Net;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

internal static class ProviderResponses
{
    public static HttpResponseMessage Json(object value) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };

    public static HttpResponseMessage Discovery(string authority, string userInfoEndpoint) =>
        Json(
            new
            {
                issuer = authority,
                jwks_uri = $"{authority}/keys",
                userinfo_endpoint = userInfoEndpoint,
            }
        );
}
