using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.BuildingBlocks.Infrastructure.Http;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public sealed class ZitadelAccountsTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
    private readonly string _keyId = Guid.NewGuid().ToString();
    private readonly string _userId = Guid.NewGuid().ToString();
    private readonly string _subject = Guid.NewGuid().ToString();
    private RSA _key = null!;
    private FakeTimeProvider _time = null!;
    private ManagementHandler _handler = null!;
    private GameOverFactory _factory = null!;
    private IIdentityProviderAccounts _accounts = null!;

    private const string Authority = "https://issuer.test";
    private const string KeySetting = "IdentityProvider:Management:ServiceAccountKey";

    [SetUp]
    public void SetUp()
    {
        _key = RSA.Create(2048);
        _time = new FakeTimeProvider(_now);
        _handler = new ManagementHandler();
        _factory = CreateFactory(KeyJson());
        _accounts = _factory.Services.GetRequiredService<IIdentityProviderAccounts>();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _factory.DisposeAsync();
        _handler.Dispose();
        _key.Dispose();
    }

    [Test]
    public void Parse_ReturnsKey_WhenJsonIsValid()
    {
        // Arrange
        var json = KeyJson();

        // Act
        var result = ZitadelServiceAccountKey.Parse(json);

        // Assert
        var key = result.Value.ShouldBeOfType<ZitadelServiceAccountKey>();
        string.Equals(key.KeyId, _keyId, StringComparison.Ordinal).ShouldBeTrue();
        string.Equals(key.UserId, _userId, StringComparison.Ordinal).ShouldBeTrue();
        string.Equals(key.PrivateKeyPem, _key.ExportPkcs8PrivateKeyPem(), StringComparison.Ordinal).ShouldBeTrue();
        key.ToString().ShouldNotContain(key.PrivateKeyPem);
    }

    [TestCase("missing")]
    [TestCase("invalid")]
    public void Parse_ReturnsError_WhenFieldMissingOrKeyIsNotRsaPem(string problem)
    {
        // Arrange
        var secret = Guid.NewGuid().ToString();
        var json =
            problem == "missing"
                ? JsonSerializer.Serialize(new { keyId = _keyId, key = secret })
                : JsonSerializer.Serialize(
                    new
                    {
                        keyId = _keyId,
                        key = secret,
                        userId = _userId,
                    }
                );

        // Act
        var result = ZitadelServiceAccountKey.Parse(json);

        // Assert
        var error = result.Value.ShouldBeOfType<ValidationError>();
        string.Join(' ', error.Errors).ShouldNotContain(secret);
    }

    [Test]
    public void Parse_ReturnsError_WhenPemContainsOnlyPublicKey()
    {
        // Arrange
        var pem = _key.ExportSubjectPublicKeyInfoPem();
        var json = JsonSerializer.Serialize(
            new
            {
                keyId = _keyId,
                key = pem,
                userId = _userId,
            }
        );

        // Act
        var result = ZitadelServiceAccountKey.Parse(json);

        // Assert
        var error = result.Value.ShouldBeOfType<ValidationError>();
        string.Join(' ', error.Errors).ShouldNotContain(pem);
    }

    [Test]
    public async Task Start_Fails_WhenServiceAccountKeyIsMalformed()
    {
        // Arrange
        var secret = Guid.NewGuid().ToString();
        await using var factory = CreateFactory(secret);

        // Act
        Func<HttpClient> start = factory.CreateClient;

        // Assert
        var error = start.ShouldThrow<OptionsValidationException>();
        error.Message.ShouldContain(KeySetting);
        error.Message.ShouldNotContain(secret);
    }

    [Test]
    public void Validate_Succeeds_WhenServiceAccountKeyIsValid()
    {
        // Arrange
        var options = new IdentityProviderOptions
        {
            Authority = new Uri(Authority),
            Audience = "api",
            ParentClientId = "panel",
            Management = new IdentityProviderManagementOptions { ServiceAccountKey = KeyJson() },
        };
        var validator = new ZitadelKeyValidator();

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public async Task DeleteAccount_SendsDeleteWithManagementToken_WhenAccountExists()
    {
        // Arrange
        var account = new ProviderAccount(Authority, _subject);

        // Act
        await _accounts.DeleteAccount(account, Cancellation);

        // Assert
        var request = _handler.Requests.Single(item => item.Path.StartsWith("/v2/users/", StringComparison.Ordinal));
        request.Method.ShouldBe(HttpMethod.Delete);
        string.Equals(request.Path, $"/v2/users/{_subject}", StringComparison.Ordinal).ShouldBeTrue();
        string.Equals(request.Authorization, $"Bearer {_handler.AccessToken}", StringComparison.Ordinal).ShouldBeTrue();
        var texts = _factory
            .Services.GetRequiredService<FakeLogCollector>()
            .GetSnapshot()
            .SelectMany(LogCapture.Texts)
            .ToArray();
        texts.ShouldNotContain(text => text.Contains(_subject, StringComparison.Ordinal));
        texts.ShouldNotContain(text => text.Contains(_handler.AccessToken, StringComparison.Ordinal));
        texts.ShouldNotContain(text => text.Contains(_key.ExportPkcs8PrivateKeyPem(), StringComparison.Ordinal));
    }

    [Test]
    public async Task DeleteAccount_Succeeds_WhenUserIsAlreadyGone()
    {
        // Arrange
        _handler.DeleteUserStatus = HttpStatusCode.NotFound;

        // Act
        await _accounts.DeleteAccount(new ProviderAccount(Authority, _subject), Cancellation);

        // Assert
        _handler.Requests.Count(item => item.Method == HttpMethod.Delete).ShouldBe(1);
    }

    [TestCase(".")]
    [TestCase("..")]
    public async Task DeleteAccount_ThrowsWithoutSendingRequests_WhenSubjectIsDotSegment(string subject)
    {
        // Act
        await Should.ThrowAsync<ArgumentException>(() =>
            _accounts.DeleteAccount(new ProviderAccount(Authority, subject), Cancellation)
        );

        // Assert
        _handler.Requests.ShouldBeEmpty();
    }

    [Test]
    public async Task EndSessions_DeletesEverySessionOfUser_WhenUserHasSessions()
    {
        // Arrange
        var first = Guid.NewGuid().ToString();
        var second = Guid.NewGuid().ToString();
        _handler.SessionBatches.Enqueue([first, second]);
        _handler.SessionBatches.Enqueue([]);

        // Act
        await _accounts.EndSessions(new ProviderAccount(Authority, _subject), Cancellation);

        // Assert
        var searches = _handler.Requests.Where(item => item.Path == "/v2/sessions/search").ToArray();
        searches.Length.ShouldBe(2);
        foreach (var search in searches)
        {
            using var json = JsonDocument.Parse(search.Body);
            var user = json.RootElement.GetProperty("queries")[0].GetProperty("userIdQuery").GetProperty("id");
            string.Equals(user.GetString(), _subject, StringComparison.Ordinal).ShouldBeTrue();
        }
        var deletes = _handler.Requests.Where(item => item.Method == HttpMethod.Delete).ToArray();
        deletes.Length.ShouldBe(2);
        deletes.ShouldContain(item => item.Path == $"/v2/sessions/{first}" && item.Body == "{}");
        deletes.ShouldContain(item => item.Path == $"/v2/sessions/{second}" && item.Body == "{}");
    }

    [Test]
    public async Task EndSessions_Succeeds_WhenSessionIsAlreadyGone()
    {
        // Arrange
        _handler.DeleteSessionStatus = HttpStatusCode.NotFound;
        _handler.SessionBatches.Enqueue([Guid.NewGuid().ToString()]);
        _handler.SessionBatches.Enqueue([]);

        // Act
        await _accounts.EndSessions(new ProviderAccount(Authority, _subject), Cancellation);

        // Assert
        _handler.Requests.Count(item => item.Method == HttpMethod.Delete).ShouldBe(1);
    }

    [Test]
    public async Task EndSessions_Succeeds_WhenTenthBatchWasLast()
    {
        // Arrange
        for (var round = 0; round < 10; round++)
            _handler.SessionBatches.Enqueue([Guid.NewGuid().ToString()]);
        _handler.SessionBatches.Enqueue([]);

        // Act
        await _accounts.EndSessions(new ProviderAccount(Authority, _subject), Cancellation);

        // Assert
        _handler.Requests.Count(item => item.Path == "/v2/sessions/search").ShouldBe(11);
        _handler.Requests.Count(item => item.Method == HttpMethod.Delete).ShouldBe(10);
    }

    [Test]
    public async Task EndSessions_Throws_WhenSessionsRemainAfterTenRounds()
    {
        // Arrange
        for (var round = 0; round < 11; round++)
            _handler.SessionBatches.Enqueue([Guid.NewGuid().ToString()]);

        // Act
        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            _accounts.EndSessions(new ProviderAccount(Authority, _subject), Cancellation)
        );

        // Assert
        error.Message.ShouldNotContain(_subject);
        _handler.Requests.Count(item => item.Path == "/v2/sessions/search").ShouldBe(11);
        _handler.Requests.Count(item => item.Method == HttpMethod.Delete).ShouldBe(10);
    }

    [Test]
    public async Task EndSessions_Succeeds_WhenEmptyListIsOmitted()
    {
        // Arrange
        _handler.OmitEmptySessions = true;
        _handler.SessionBatches.Enqueue([]);

        // Act
        await _accounts.EndSessions(new ProviderAccount(Authority, _subject), Cancellation);

        // Assert
        _handler.Requests.Count(item => item.Path == "/v2/sessions/search").ShouldBe(1);
        _handler.Requests.ShouldNotContain(item => item.Method == HttpMethod.Delete);
    }

    [TestCase(".")]
    [TestCase("..")]
    public async Task EndSessions_ThrowsWithoutDeleting_WhenSessionIdIsDotSegment(string session)
    {
        // Arrange
        _handler.SessionBatches.Enqueue([session]);

        // Act
        await Should.ThrowAsync<ArgumentException>(() =>
            _accounts.EndSessions(new ProviderAccount(Authority, _subject), Cancellation)
        );

        // Assert
        _handler.Requests.ShouldNotContain(item => item.Method == HttpMethod.Delete);
    }

    [Test]
    public async Task EndSessions_Throws_WhenSessionHasNoId()
    {
        // Arrange
        _handler.SessionWithoutId = true;

        // Act
        await Should.ThrowAsync<ExternalApiException>(() =>
            _accounts.EndSessions(new ProviderAccount(Authority, _subject), Cancellation)
        );

        // Assert
        _handler.Requests.ShouldNotContain(item => item.Method == HttpMethod.Delete);
    }

    [Test]
    public async Task DeleteAccount_SendsOnce_WhenTokenEndpointIsRetriedAndDeleteSucceeds()
    {
        // Arrange
        _handler.TokenFailures = 1;

        // Act
        await _accounts.DeleteAccount(new ProviderAccount(Authority, _subject), Cancellation);

        // Assert
        _handler.Requests.Count(item => item.Path == "/oauth/v2/token").ShouldBe(2);
        _handler.Requests.Count(item => item.Method == HttpMethod.Delete).ShouldBe(1);
    }

    [Test]
    public async Task DeleteAccount_LogsNoSubject_WhenProviderFails()
    {
        // Arrange
        _handler.DeleteUserStatus = HttpStatusCode.InternalServerError;

        // Act
        await Should.ThrowAsync<ExternalApiException>(() =>
            _accounts.DeleteAccount(new ProviderAccount(Authority, _subject), Cancellation)
        );

        // Assert
        var texts = _factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot().SelectMany(LogCapture.Texts);
        texts.ShouldNotContain(text => text.Contains(_subject, StringComparison.Ordinal));
    }

    [Test]
    public async Task DeleteAccount_SignsAssertionWithKeyAndExpectedClaims_WhenTokenIsRequested()
    {
        // Arrange
        var account = new ProviderAccount(Authority, _subject);

        // Act
        await _accounts.DeleteAccount(account, Cancellation);

        // Assert
        var tokenRequest = _handler.Requests.Single(item => item.Path == "/oauth/v2/token");
        var form = QueryHelpers.ParseQuery($"?{tokenRequest.Body}");
        form["grant_type"].ToString().ShouldBe("urn:ietf:params:oauth:grant-type:jwt-bearer");
        form["scope"].ToString().ShouldBe("openid urn:zitadel:iam:org:project:id:zitadel:aud");
        AssertAssertion(form["assertion"].ToString());
    }

    [Test]
    public async Task ManagementToken_IsReused_WhenNotExpired()
    {
        // Arrange
        var account = new ProviderAccount(Authority, _subject);
        await _accounts.DeleteAccount(account, Cancellation);

        // Act
        _time.Advance(TimeSpan.FromMinutes(3));
        await _accounts.DeleteAccount(account, Cancellation);

        // Assert
        _handler.Requests.Count(item => item.Path == "/oauth/v2/token").ShouldBe(1);
    }

    [Test]
    public async Task ManagementToken_IsRefreshed_WhenWithinOneMinuteOfExpiry()
    {
        // Arrange
        var account = new ProviderAccount(Authority, _subject);
        await _accounts.DeleteAccount(account, Cancellation);

        // Act
        _time.Advance(TimeSpan.FromMinutes(4));
        await _accounts.DeleteAccount(account, Cancellation);

        // Assert
        _handler.Requests.Count(item => item.Path == "/oauth/v2/token").ShouldBe(2);
    }

    [Test]
    public async Task Operations_Throw_WhenKeyIsNotConfigured()
    {
        // Arrange
        await using var factory = CreateFactory(null);
        var accounts = factory.Services.GetRequiredService<IIdentityProviderAccounts>();
        var account = new ProviderAccount(Authority, _subject);

        // Act
        var delete = await Should.ThrowAsync<InvalidOperationException>(() =>
            accounts.DeleteAccount(account, Cancellation)
        );
        var end = await Should.ThrowAsync<InvalidOperationException>(() => accounts.EndSessions(account, Cancellation));

        // Assert
        delete.ShouldNotBeNull();
        end.ShouldNotBeNull();
    }

    [Test]
    public async Task Operations_Throw_WhenIssuerDiffers()
    {
        // Arrange
        var account = new ProviderAccount("https://other-issuer.test", _subject);

        // Act
        var delete = await Should.ThrowAsync<InvalidOperationException>(() =>
            _accounts.DeleteAccount(account, Cancellation)
        );
        var end = await Should.ThrowAsync<InvalidOperationException>(() =>
            _accounts.EndSessions(account, Cancellation)
        );

        // Assert
        delete.ShouldNotBeNull();
        end.ShouldNotBeNull();
        _handler.Requests.ShouldBeEmpty();
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private string KeyJson() =>
        JsonSerializer.Serialize(
            new
            {
                keyId = _keyId,
                key = _key.ExportPkcs8PrivateKeyPem(),
                userId = _userId,
            }
        );

    private GameOverFactory CreateFactory(string? key) =>
        new(
            PostgresFixture.ConnectionString,
            services =>
            {
                services.UseIdentityProviderHandler(() => _handler);
                services.AddSingleton<TimeProvider>(_time);
                services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging());
            },
            settings: new Dictionary<string, string?> { [KeySetting] = key }
        );

    private void AssertAssertion(string assertion)
    {
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var principal = handler.ValidateToken(
            assertion,
            new TokenValidationParameters
            {
                ValidIssuer = _userId,
                ValidAudience = Authority,
                IssuerSigningKey = new RsaSecurityKey(_key),
                ValidateLifetime = false,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            },
            out var validated
        );
        var jwt = validated.ShouldBeOfType<JwtSecurityToken>();
        string.Equals(jwt.Header.Kid, _keyId, StringComparison.Ordinal).ShouldBeTrue();
        string.Equals(principal.FindFirst("sub")?.Value, _userId, StringComparison.Ordinal).ShouldBeTrue();
        long.TryParse(principal.FindFirst("iat")?.Value, out var issuedAt).ShouldBeTrue();
        issuedAt.ShouldBe(_now.ToUnixTimeSeconds());
        jwt.ValidTo.ShouldBe(_now.AddMinutes(5).UtcDateTime);
    }

    private sealed class ManagementHandler : HttpMessageHandler
    {
        public string AccessToken { get; } = Guid.NewGuid().ToString();

        public HttpStatusCode DeleteUserStatus { get; set; } = HttpStatusCode.OK;

        public HttpStatusCode DeleteSessionStatus { get; set; } = HttpStatusCode.OK;

        public bool OmitEmptySessions { get; set; }

        public bool SessionWithoutId { get; set; }

        public int TokenFailures { get; set; }

        public Queue<string[]> SessionBatches { get; } = new();

        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var path = request.RequestUri!.AbsolutePath;
            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RecordedRequest(request.Method, path, request.Headers.Authorization?.ToString(), body));
            if (path == "/oauth/v2/token")
                return NextTokenResponse();
            if (path == "/v2/sessions/search")
                return SessionsResponse();
            if (path.StartsWith("/v2/users/", StringComparison.Ordinal))
                return new HttpResponseMessage(DeleteUserStatus);
            if (path.StartsWith("/v2/sessions/", StringComparison.Ordinal))
                return new HttpResponseMessage(DeleteSessionStatus);
            throw new InvalidOperationException("Unexpected management request.");
        }

        private HttpResponseMessage NextTokenResponse() =>
            TokenFailures-- > 0 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : TokenResponse();

        private HttpResponseMessage TokenResponse() =>
            ProviderResponses.Json(
                new
                {
                    access_token = AccessToken,
                    token_type = "Bearer",
                    expires_in = 300,
                }
            );

        private HttpResponseMessage SessionsResponse()
        {
            if (SessionWithoutId)
                return ProviderResponses.Json(new { sessions = new[] { new { } } });
            var sessions = SessionBatches.Dequeue();
            return OmitEmptySessions && sessions.Length == 0
                ? ProviderResponses.Json(new { })
                : ProviderResponses.Json(new { sessions = sessions.Select(id => new { id }).ToArray() });
        }
    }

    private sealed record RecordedRequest(HttpMethod Method, string Path, string? Authorization, string Body);
}
