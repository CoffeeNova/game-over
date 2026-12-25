using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

internal sealed class TestIssuer : IDisposable
{
    private readonly RSA _key = RSA.Create(2048);
    private readonly RSA _otherKey = RSA.Create(2048);
    private readonly byte[] _hmacKey = RandomNumberGenerator.GetBytes(32);
    private readonly ConcurrentDictionary<string, string> _subjects = new(StringComparer.Ordinal);
    private readonly string _keyId = Guid.NewGuid().ToString();
    private int _userInfoCalls;

    public const string Authority = "https://issuer.test";
    public const string Audience = "gameover-api-test";
    public const string ParentClientId = "web-panel-test";
    public const string MetadataClaim = "urn:zitadel:iam:user:metadata";

    public TestIssuer() => Handler = new ProviderHandler(this);

    public HttpMessageHandler Handler { get; }

    public bool? EmailVerified { get; set; }

    public string? Email { get; set; }

    public string? Name { get; set; }

    // An object, so a test can send a value that is not a JSON string.
    public object? GivenName { get; set; }

    public string? UserInfoSubject { get; set; }

    public HttpStatusCode UserInfoStatus { get; set; } = HttpStatusCode.OK;

    public HttpStatusCode DiscoveryStatus { get; set; } = HttpStatusCode.OK;

    public int UserInfoCalls => _userInfoCalls;

    public string Issue(string subject, Action<TokenShape>? configure = null)
    {
        var shape = new TokenShape();
        configure?.Invoke(shape);
        var token = MakeToken(subject, shape);
        _subjects[token] = subject;
        return token;
    }

    // The access token Zitadel v4.22.0 issues to a PC through the JWT profile grant, as recorded on 2026-12-13.
    public string IssueDevice(string subject, Guid familyId, Action<TokenShape>? configure = null)
    {
        var shape = new TokenShape { AuthorizedParty = null, ClientId = subject };
        shape.Claims[MetadataClaim] = Metadata(familyId);
        configure?.Invoke(shape);
        return MakeToken(subject, shape);
    }

    // The ID token of the same grant: azp, a second audience, at_hash, auth_time, and a lifetime of 0 seconds.
    public string IssueDeviceIdToken(string subject, Guid familyId)
    {
        var shape = new TokenShape
        {
            AuthorizedParty = subject,
            ClientId = subject,
            ExpiresAt = DateTimeOffset.UtcNow,
        };
        shape.ExtraAudiences.Add(subject);
        shape.Claims["at_hash"] = "recorded-hash";
        shape.Claims["auth_time"] = EpochTime.GetIntDate(DateTime.UtcNow.AddMinutes(-2));
        shape.Claims[MetadataClaim] = Metadata(familyId);
        return MakeToken(subject, shape);
    }

    public static Dictionary<string, string> Metadata(Guid familyId) =>
        new() { ["family_id"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(familyId.ToString("D"))) };

    public void Dispose()
    {
        Handler.Dispose();
        _key.Dispose();
        _otherKey.Dispose();
    }

    private string MakeToken(string subject, TokenShape shape)
    {
        var payload = new JwtPayload();
        foreach (var claim in shape.LeadingClaims)
            payload[claim.Key] = claim.Value;
        payload["iss"] = shape.Issuer;
        payload["sub"] = subject;
        payload["aud"] = Audiences(shape);
        payload["exp"] = EpochTime.GetIntDate(shape.ExpiresAt.UtcDateTime);
        payload["nbf"] = EpochTime.GetIntDate(shape.NotBefore.UtcDateTime);
        payload["iat"] = EpochTime.GetIntDate(DateTime.UtcNow.AddMinutes(-2));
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

    private static object Audiences(TokenShape shape)
    {
        if (shape.ExtraAudiences.Count == 0)
            return shape.Audience;
        List<string> audiences = [shape.Audience, .. shape.ExtraAudiences];
        return audiences;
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

    private HttpResponseMessage Discovery() =>
        DiscoveryStatus == HttpStatusCode.OK
            ? ProviderResponses.Discovery(Authority, $"{Authority}/userinfo")
            : new HttpResponseMessage(DiscoveryStatus);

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
        if (Name is not null)
            claims["name"] = Name;
        if (GivenName is not null)
            claims["given_name"] = GivenName;
        if (EmailVerified is not null)
            claims["email_verified"] = EmailVerified;
        return ProviderResponses.Json(claims);
    }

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
                "/.well-known/openid-configuration" => _issuer.Discovery(),
                "/keys" => ProviderResponses.Json(_issuer.Keys()),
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

    public List<string> ExtraAudiences { get; } = [];

    public string? AuthorizedParty { get; set; } = TestIssuer.ParentClientId;

    public string? ClientId { get; set; }

    public DateTimeOffset ExpiresAt { get; set; } = DateTimeOffset.UtcNow.AddMinutes(15);

    public DateTimeOffset NotBefore { get; set; } = DateTimeOffset.UtcNow.AddMinutes(-2);

    public TokenSigning Signing { get; set; }

    public Dictionary<string, object> Claims { get; } = [with(StringComparer.Ordinal)];

    // Written before the standard claims, so a case variant such as SUB comes first in the payload.
    public Dictionary<string, object> LeadingClaims { get; } = [with(StringComparer.Ordinal)];
}
