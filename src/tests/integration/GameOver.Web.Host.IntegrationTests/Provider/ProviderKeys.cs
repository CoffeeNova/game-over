using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Web.Host.IntegrationTests.Provider;

// Signs ID tokens and makes opaque codes, access tokens, and refresh tokens.
internal sealed class ProviderKeys : IDisposable
{
    private readonly RSA _key = RSA.Create(2048);
    private readonly string _keyId = Guid.NewGuid().ToString();

    public object PublicKeys()
    {
        var parameters = _key.ExportParameters(includePrivateParameters: false);
        return new
        {
            keys = new[]
            {
                new
                {
                    kty = "RSA",
                    use = "sig",
                    kid = _keyId,
                    alg = SecurityAlgorithms.RsaSha256,
                    n = Base64UrlEncoder.Encode(parameters.Modulus),
                    e = Base64UrlEncoder.Encode(parameters.Exponent),
                },
            },
        };
    }

    public string IdToken(string issuer, string audience, ProviderAccount account, string? nonce)
    {
        Dictionary<string, object> claims = new()
        {
            ["sub"] = account.Subject,
            ["email"] = account.Email,
            ["family_name"] = account.FamilyName,
        };
        if (nonce is not null)
            claims["nonce"] = nonce;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = claims,
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new(new RsaSecurityKey(_key) { KeyId = _keyId }, SecurityAlgorithms.RsaSha256),
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public static string Opaque(string kind, int padding = 0) =>
        $"{kind}-{Guid.NewGuid():N}{RandomNumberGenerator.GetString("abcdefghijklmnopqrstuvwxyz", padding)}";

    public void Dispose() => _key.Dispose();
}
