using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

internal sealed class TestIssuer : IDisposable
{
    public const string Authority = "https://issuer.test";
    public const string Audience = "gameover-api-test";
    public const string ParentClientId = "web-panel-test";

    private readonly RSA _key = RSA.Create(2048);
    private readonly RSA _otherKey = RSA.Create(2048);
    private readonly byte[] _hmacKey = RandomNumberGenerator.GetBytes(32);
    private readonly ConcurrentDictionary<string, string> _subjects = new(StringComparer.Ordinal);
    private readonly string _keyId = Guid.NewGuid().ToString();
    private int _userInfoCalls;

    public TestIssuer() => Handler = new ProviderHandler(this);

    public HttpMessageHandler Handler { get; }

    public bool? EmailVerified { get; set; }

    public string? Email { get; set; }

    public string? UserInfoSubject { get; set; }

    public HttpStatusCode UserInfoStatus { get; set; } = HttpStatusCode.OK;

    public int UserInfoCalls => _userInfoCalls;

    public string Issue(string subject, Action<TokenShape>? configure = null)
    {
        var shape = new TokenShape();
        configure?.Invoke(shape);
        var token = MakeToken(subject, shape);
        _subjects[token] = subject;
        return token;
    }

    public void Dispose()
    {
        Handler.Dispose();
        _key.Dispose();
        _otherKey.Dispose();
    }

    private string MakeToken(string subject, TokenShape shape)
    {
        var payload = new JwtPayload
        {
            ["iss"] = shape.Issuer,
            ["sub"] = subject,
            ["aud"] = shape.Audience,
            ["exp"] = EpochTime.GetIntDate(shape.ExpiresAt.UtcDateTime),
            ["nbf"] = EpochTime.GetIntDate(shape.NotBefore.UtcDateTime),
            ["iat"] = EpochTime.GetIntDate(DateTime.UtcNow.AddMinutes(-2)),
        };
        if (shape.AuthorizedParty is not null)
            payload["azp"] = shape.AuthorizedParty;
        if (shape.ClientId is not null)
            payload["client_id"] = shape.ClientId;
        foreach (var claim in shape.Claims)
            payload[claim.Key] = claim.Value;

        JwtHeader header = [with(Credentials(shape.Signing))];
        var token = new JwtSecurityToken(header, payload);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private SigningCredentials? Credentials(TokenSigning signing) =>
        signing switch
        {
            TokenSigning.Rsa => new SigningCredentials(
                new RsaSecurityKey(_key) { KeyId = _keyId },
                SecurityAlgorithms.RsaSha256
            ),
            TokenSigning.OtherRsa => new SigningCredentials(
                new RsaSecurityKey(_otherKey) { KeyId = Guid.NewGuid().ToString() },
                SecurityAlgorithms.RsaSha256
            ),
            TokenSigning.Hmac => new SigningCredentials(
                new SymmetricSecurityKey(_hmacKey),
                SecurityAlgorithms.HmacSha256
            ),
            TokenSigning.None => null,
            _ => throw new ArgumentOutOfRangeException(nameof(signing)),
        };

    private object Keys()
    {
        var parameters = _key.ExportParameters(false);
        return new
        {
            keys = new[]
            {
                new
                {
                    kty = "RSA",
                    use = "sig",
                    kid = _keyId,
                    alg = "RS256",
                    n = Base64UrlEncoder.Encode(parameters.Modulus),
                    e = Base64UrlEncoder.Encode(parameters.Exponent),
                },
            },
        };
    }

    private HttpResponseMessage UserInfo(HttpRequestMessage request)
    {
        Interlocked.Increment(ref _userInfoCalls);
        if (UserInfoStatus != HttpStatusCode.OK)
            return new HttpResponseMessage(UserInfoStatus);
        var token = request.Headers.Authorization?.Parameter ?? throw new InvalidOperationException("Bearer missing.");
        var subject = UserInfoSubject ?? _subjects[token];
        Dictionary<string, object> claims = new() { ["sub"] = subject };
        if (Email is not null)
            claims["email"] = Email;
        if (EmailVerified is not null)
            claims["email_verified"] = EmailVerified;
        return Json(claims);
    }

    private static HttpResponseMessage Json(object value) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json"),
        };

    private sealed class ProviderHandler : HttpMessageHandler
    {
        private readonly TestIssuer _issuer;

        public ProviderHandler(TestIssuer issuer) => _issuer = issuer;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var response = request.RequestUri?.AbsolutePath switch
            {
                "/.well-known/openid-configuration" => Json(
                    new
                    {
                        issuer = Authority,
                        jwks_uri = $"{Authority}/keys",
                        userinfo_endpoint = $"{Authority}/userinfo",
                    }
                ),
                "/keys" => Json(_issuer.Keys()),
                "/userinfo" => _issuer.UserInfo(request),
                _ => throw new InvalidOperationException("Unexpected test provider request."),
            };
            return Task.FromResult(response);
        }
    }
}

internal enum TokenSigning
{
    Rsa,
    OtherRsa,
    Hmac,
    None,
}

internal sealed class TokenShape
{
    public string Issuer { get; set; } = TestIssuer.Authority;

    public string Audience { get; set; } = TestIssuer.Audience;

    public string? AuthorizedParty { get; set; } = TestIssuer.ParentClientId;

    public string? ClientId { get; set; }

    public DateTimeOffset ExpiresAt { get; set; } = DateTimeOffset.UtcNow.AddMinutes(15);

    public DateTimeOffset NotBefore { get; set; } = DateTimeOffset.UtcNow.AddMinutes(-2);

    public TokenSigning Signing { get; set; }

    public Dictionary<string, object> Claims { get; } = [with(StringComparer.Ordinal)];
}
