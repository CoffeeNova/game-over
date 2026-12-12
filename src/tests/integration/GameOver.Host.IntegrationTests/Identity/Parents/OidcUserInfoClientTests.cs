using System.Diagnostics;
using System.Net;
using GameOver.BuildingBlocks.Infrastructure.Http;
using GameOver.Identity.Application.Parents.IdentifyParent;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public sealed class OidcUserInfoClientTests
{
    private static readonly DateTimeOffset _expiresAt = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly string _subject = Guid.NewGuid().ToString();
    private readonly string _token = Guid.NewGuid().ToString();
    private UserInfoHandler _handler = null!;
    private GameOverFactory _factory = null!;
    private IUserInfoClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _handler = new UserInfoHandler(_subject);
        _factory = new GameOverFactory(PostgresFixture.ConnectionString, services =>
            services.UseIdentityProviderHandler(() => _handler)
        );
        _client = _factory.Services.GetRequiredService<IUserInfoClient>();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _factory.DisposeAsync();
        _handler.Dispose();
    }

    [Test]
    public async Task GetUserInfo_ReadsSubjectAndFlag_WhenProviderAnswers()
    {
        // Arrange
        _handler.Verified = true;

        // Act
        var result = await _client.GetUserInfo(_token, _expiresAt, CancellationToken.None);

        // Assert
        result.Subject.ShouldBe(_subject);
        result.EmailVerified.ShouldBe(true);
    }

    [Test]
    public async Task GetUserInfo_ReturnsNullFlag_WhenClaimIsAbsent()
    {
        // Arrange
        _handler.Verified = null;

        // Act
        var result = await _client.GetUserInfo(_token, _expiresAt, CancellationToken.None);

        // Assert
        result.EmailVerified.ShouldBeNull();
    }

    [Test]
    public async Task GetUserInfo_ReturnsNullFlag_WhenClaimIsNotBoolean()
    {
        // Arrange
        _handler.VerifiedText = "true";

        // Act
        var result = await _client.GetUserInfo(_token, _expiresAt, CancellationToken.None);

        // Assert
        result.Subject.ShouldBe(_subject);
        result.EmailVerified.ShouldBeNull();
    }

    [Test]
    public async Task GetUserInfo_CallsProviderOnce_WhenSameTokenIsUsedTwice()
    {
        // Arrange
        await _client.GetUserInfo(_token, _expiresAt, CancellationToken.None);

        // Act
        await _client.GetUserInfo(_token, _expiresAt, CancellationToken.None);

        // Assert
        _handler.UserInfoCalls.ShouldBe(1);
    }

    [Test]
    public async Task GetUserInfo_CallsProviderOnce_WhenSameTokenIsUsedConcurrently()
    {
        // Arrange
        _handler.BlockUserInfo();
        var first = _client.GetUserInfo(_token, _expiresAt, CancellationToken.None);
        await _handler.UserInfoStarted;

        // Act
        var second = _client.GetUserInfo(_token, _expiresAt, CancellationToken.None);
        _handler.ReleaseUserInfo();
        await Task.WhenAll(first, second);

        // Assert
        _handler.UserInfoCalls.ShouldBe(1);
    }

    [Test]
    public async Task GetUserInfo_CallsAgain_WhenTokenDiffers()
    {
        // Arrange
        await _client.GetUserInfo(_token, _expiresAt, CancellationToken.None);

        // Act
        await _client.GetUserInfo(Guid.NewGuid().ToString(), _expiresAt, CancellationToken.None);

        // Assert
        _handler.UserInfoCalls.ShouldBe(2);
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public async Task GetUserInfo_Throws_WhenProviderAnswersError(HttpStatusCode status)
    {
        // Arrange
        _handler.UserInfoStatus = status;

        // Act
        var exception = await Should.ThrowAsync<ExternalApiException>(() =>
            _client.GetUserInfo(_token, _expiresAt, CancellationToken.None)
        );

        // Assert
        exception.Message.ShouldNotContain(_token);
        exception.StatusCode.ShouldBe(status);
    }

    [Test]
    public async Task GetUserInfo_RetriesWithoutDelay_WhenProviderAnswersServerError()
    {
        // Arrange
        _handler.UserInfoStatus = HttpStatusCode.InternalServerError;
        var started = Stopwatch.GetTimestamp();

        // Act
        await Should.ThrowAsync<ExternalApiException>(() =>
            _client.GetUserInfo(_token, _expiresAt, CancellationToken.None)
        );

        // Assert
        _handler.UserInfoCalls.ShouldBe(4);
        Stopwatch.GetElapsedTime(started).ShouldBeLessThan(TimeSpan.FromSeconds(1));
    }

    [Test]
    public async Task GetUserInfo_Throws_WhenSubjectIsMissing()
    {
        // Arrange
        _handler.OmitSubject = true;

        // Act
        var exception = await Should.ThrowAsync<ExternalApiException>(() =>
            _client.GetUserInfo(_token, _expiresAt, CancellationToken.None)
        );

        // Assert
        exception.Message.ShouldNotContain(_token);
    }

    [Test]
    public async Task GetUserInfo_ThrowsWithoutSending_WhenUserInfoUsesHttpAndInsecureHttpIsNotAllowed()
    {
        // Arrange
        _handler.UserInfoEndpoint = "http://issuer.test/userinfo";
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString, services =>
            services.UseIdentityProviderHandler(() => _handler)
        );
        var client = factory.Services.GetRequiredService<IUserInfoClient>();

        // Act
        await Should.ThrowAsync<InvalidOperationException>(() =>
            client.GetUserInfo(_token, _expiresAt, CancellationToken.None)
        );

        // Assert
        _handler.UserInfoCalls.ShouldBe(0);
    }

    [Test]
    public async Task GetUserInfo_SendsRequest_WhenUserInfoUsesHttpAndInsecureHttpIsAllowed()
    {
        // Arrange
        _handler.UserInfoEndpoint = "http://issuer.test/userinfo";
        Dictionary<string, string?> settings = new() { ["IdentityProvider:AllowInsecureHttp"] = "true" };
        await using var factory = new GameOverFactory(
            PostgresFixture.ConnectionString,
            services => services.UseIdentityProviderHandler(() => _handler),
            settings
        );
        var client = factory.Services.GetRequiredService<IUserInfoClient>();

        // Act
        var result = await client.GetUserInfo(_token, _expiresAt, CancellationToken.None);

        // Assert
        result.Subject.ShouldBe(_subject);
        _handler.UserInfoCalls.ShouldBe(1);
    }

    private sealed class UserInfoHandler : HttpMessageHandler
    {
        private readonly string _subject;
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _blocked;
        private int _userInfoCalls;

        public UserInfoHandler(string subject) => _subject = subject;

        public bool? Verified { get; set; }

        public bool OmitSubject { get; set; }

        public string? VerifiedText { get; set; }

        public string UserInfoEndpoint { get; set; } = "https://issuer.test/userinfo";

        public HttpStatusCode UserInfoStatus { get; set; } = HttpStatusCode.OK;

        public int UserInfoCalls => _userInfoCalls;

        public Task UserInfoStarted => _started.Task;

        public void BlockUserInfo() => _blocked = true;

        public void ReleaseUserInfo() => _release.SetResult();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/.well-known/openid-configuration")
                return ProviderResponses.Discovery("https://issuer.test", UserInfoEndpoint);
            if (path == "/keys")
                return ProviderResponses.Json(new { keys = Array.Empty<object>() });
            if (path == "/userinfo")
            {
                var response = UserInfo(request);
                _started.TrySetResult();
                if (_blocked)
                    await _release.Task.WaitAsync(cancellationToken);
                return response;
            }
            throw new InvalidOperationException("Unexpected test provider request.");
        }

        private HttpResponseMessage UserInfo(HttpRequestMessage request)
        {
            request.Headers.Authorization.ShouldNotBeNull().Scheme.ShouldBe("Bearer");
            Interlocked.Increment(ref _userInfoCalls);
            if (UserInfoStatus != HttpStatusCode.OK)
                return new HttpResponseMessage(UserInfoStatus);
            if (OmitSubject)
                return ProviderResponses.Json(new { email_verified = true });
            if (VerifiedText is not null)
                return ProviderResponses.Json(new { sub = _subject, email_verified = VerifiedText });
            if (Verified is null)
                return ProviderResponses.Json(new { sub = _subject });
            return ProviderResponses.Json(new { sub = _subject, email_verified = Verified });
        }
    }
}
