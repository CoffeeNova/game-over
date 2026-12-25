using System.Net;
using GameOver.Web.Host.Provider;
using Microsoft.Extensions.Logging;

namespace GameOver.Web.Host.UnitTests.Provider;

public sealed class ProviderTokenClientTests
{
    private ScriptedProvider _provider;

    // Real time: a request that never comes must fail the test instead of blocking the run.
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    [SetUp]
    public void CreateProvider() => _provider = new ScriptedProvider();

    [TearDown]
    public void AssertPrivateLogs()
    {
        var logs = _provider.Logs.GetSnapshot().Select(record => $"{record.Message} {record.Exception}").ToList();
        string[] secrets =
        [
            "access-token",
            "refresh-token",
            "id-token",
            ScriptedProvider.Subject,
            ScriptedProvider.ClientSecret,
            ScriptedProvider.ErrorDescription,
        ];
        foreach (var secret in secrets)
            logs.ShouldNotContain(text => text.Contains(secret, StringComparison.Ordinal));

        _provider.Dispose();
    }

    [Test]
    public async Task Renew_ReturnsNewTokens_WhenProviderAccepts()
    {
        // Arrange
        var idToken = _provider.IdToken();
        _provider.Answers(Answer(idToken));

        // Act
        var result = await _provider.Renew();

        // Assert
        var expiresAt = _provider.Clock.GetUtcNow().AddSeconds(900);
        result.Value.ShouldBe(new SessionTokens("new-access-token", "new-refresh-token", idToken, expiresAt));
        _provider.Logs.Count.ShouldBe(0);
    }

    [Test]
    public async Task Renew_SendsRefreshTokenAsClient_WhenCalled()
    {
        // Arrange
        _provider.Answers(Answer(_provider.IdToken()));

        // Act
        await _provider.Renew();

        // Assert
        _provider.RequestPath.ShouldBe("/token");
        string[] fields =
        [
            "grant_type=refresh_token",
            "refresh_token=old-refresh-token",
            $"client_id={ScriptedProvider.ClientId}",
            $"client_secret={ScriptedProvider.ClientSecret}",
        ];
        _provider.RequestBody.ShouldNotBeNull().Split('&').ShouldBe(fields, ignoreOrder: true);
    }

    [Test]
    public async Task Renew_KeepsIdToken_WhenAnswerHasNone()
    {
        // Arrange
        _provider.Answers(Answer(idToken: null));

        // Act
        var result = await _provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<SessionTokens>().IdToken.ShouldBe(_provider.Old.IdToken);
    }

    [TestCase("invalid_grant")]
    [TestCase("invalid_request")]
    public async Task Renew_ReturnsRefused_WhenProviderRefusesToken(string error)
    {
        // Arrange
        _provider.AnswersError(HttpStatusCode.BadRequest, error);

        // Act
        var result = await _provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<SessionRefusedError>();
        AssertLog(LogLevel.Information, "Refused", error);
    }

    [Test]
    public async Task Renew_ReturnsRefused_WhenIdTokenIsInvalid(
        [Values(
            IdTokenDefect.Subject,
            IdTokenDefect.Issuer,
            IdTokenDefect.Audience,
            IdTokenDefect.Key,
            IdTokenDefect.Expired,
            IdTokenDefect.NoSignature
        )]
            IdTokenDefect defect
    )
    {
        // Arrange
        _provider.Answers(Answer(_provider.IdToken(defect)));

        // Act
        var result = await _provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<SessionRefusedError>();
        AssertLog(LogLevel.Warning, "InvalidIdToken");
    }

    [Test]
    public async Task Renew_ReturnsNewTokens_WhenSigningKeyWasRotated()
    {
        // Arrange
        using var provider = new ScriptedProvider(rotatesKeys: true);
        provider.Answers(Answer(provider.IdTokenSignedWithNextKey()));

        // Act
        var result = await provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<SessionTokens>();
    }

    [TestCase("/.well-known/openid-configuration", HttpStatusCode.OK, "<html>")]
    [TestCase("/keys", HttpStatusCode.OK, "<html>")]
    [TestCase("/.well-known/openid-configuration", HttpStatusCode.ServiceUnavailable, "")]
    [TestCase("/keys", HttpStatusCode.ServiceUnavailable, "")]
    public async Task Renew_ReturnsRefused_WhenNewSigningKeysCannotBeLoaded(
        string path,
        HttpStatusCode status,
        string body
    )
    {
        // Arrange
        using var provider = new ScriptedProvider(rotatesKeys: true);
        provider.ReloadAnswers(path, status, body);
        provider.Answers(Answer(provider.IdTokenSignedWithNextKey()));

        // Act
        var result = await provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<SessionRefusedError>();
        provider.SingleLog.GetStructuredStateValue("FailureKind").ShouldBe("InvalidIdToken");
    }

    [Test]
    public async Task Renew_ReturnsRefused_WhenNewSigningKeysDoNotArriveWithinTenSeconds()
    {
        // Arrange
        // Without rotating keys no background refresh asks for the same document.
        var arrived = _provider.DocumentNeverArrives("/keys");
        _provider.AnswersAfter(TimeSpan.FromSeconds(6), Answer(_provider.IdTokenSignedWithNextKey()));
        var renewal = _provider.Renew();
        await arrived.WaitAsync(_patience);

        // Act
        _provider.Clock.Advance(TimeSpan.FromSeconds(4));
        var result = await renewal.WaitAsync(_patience);

        // Assert
        result.Value.ShouldBeOfType<SessionRefusedError>();
    }

    [Test]
    public async Task Renew_ReturnsRefused_WhenIdTokenIsNotAToken()
    {
        // Arrange
        _provider.Answers(Answer("no-id-token"));

        // Act
        var result = await _provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<SessionRefusedError>();
        AssertLog(LogLevel.Warning, "InvalidIdToken");
    }

    [TestCase(HttpStatusCode.InternalServerError)]
    [TestCase(HttpStatusCode.ServiceUnavailable)]
    [TestCase(HttpStatusCode.TooManyRequests)]
    public async Task Renew_ReturnsUnavailable_WhenProviderIsOverloaded(HttpStatusCode status)
    {
        // Arrange
        _provider.Answers(status, "try later");

        // Act
        var result = await _provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
        AssertLog(LogLevel.Warning, "Unavailable");
    }

    [Test]
    public async Task Renew_ReturnsUnavailable_WhenConnectionFails()
    {
        // Arrange
        _provider.Throws(new HttpRequestException("refused"));

        // Act
        var result = await _provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
        AssertLog(LogLevel.Warning, "Unavailable");
    }

    [Test]
    public async Task Renew_ReturnsUnavailable_WhenAnswerTakesTenSeconds()
    {
        // Arrange
        var arrived = _provider.NeverAnswers();
        var renewal = _provider.Renew();
        await arrived.WaitAsync(_patience);

        // Act
        _provider.Clock.Advance(TimeSpan.FromSeconds(10));
        var result = await renewal.WaitAsync(_patience);

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
        AssertLog(LogLevel.Warning, "Unavailable");
    }

    [Test]
    public async Task Renew_ReturnsUnavailable_WhenDiscoveryDocumentDoesNotArriveWithinTenSeconds()
    {
        // Arrange
        using var provider = new ScriptedProvider(rotatesKeys: true);
        var arrived = provider.FirstLoadNeverArrives("/.well-known/openid-configuration");
        var renewal = provider.Renew();
        await arrived.WaitAsync(_patience);

        // Act
        provider.Clock.Advance(TimeSpan.FromSeconds(10));
        var result = await renewal.WaitAsync(_patience);

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
    }

    [TestCase(HttpStatusCode.OK, "<html>")]
    [TestCase(HttpStatusCode.OK, "null")]
    [TestCase(HttpStatusCode.OK, "{}")]
    [TestCase(HttpStatusCode.OK, """{"access_token":"new-access-token","refresh_token":"new-refresh-token"}""")]
    [TestCase(HttpStatusCode.OK, """{"refresh_token":"new-refresh-token","expires_in":900}""")]
    [TestCase(HttpStatusCode.BadRequest, "<html>")]
    public async Task Renew_ReturnsUnavailable_WhenBodyIsUnreadable(HttpStatusCode status, string body)
    {
        // Arrange
        _provider.Answers(status, body);

        // Act
        var result = await _provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
        AssertLog(LogLevel.Warning, "UnreadableAnswer");
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("old-refresh-token")]
    public async Task Renew_ReturnsUnavailable_WhenRefreshTokenIsNotNew(string? refreshToken)
    {
        // Arrange
        _provider.Answers(Answer(_provider.IdToken(), refreshToken));

        // Act
        var result = await _provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
        AssertLog(LogLevel.Error, "NoNewRefreshToken");
    }

    [TestCase(HttpStatusCode.BadRequest, "invalid_client", "invalid_client")]
    [TestCase(HttpStatusCode.Unauthorized, "invalid_client", "invalid_client")]
    [TestCase(HttpStatusCode.BadRequest, "Anna Smith", "unknown")]
    public async Task Renew_ReturnsUnavailable_WhenConfigurationIsWrong(
        HttpStatusCode status,
        string error,
        string logged
    )
    {
        // Arrange
        _provider.AnswersError(status, error);

        // Act
        var result = await _provider.Renew();

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
        AssertLog(LogLevel.Error, "UnexpectedError", logged);
    }

    [Test]
    public async Task Revoke_ReturnsRevoked_WhenProviderAccepts()
    {
        // Arrange
        _provider.Answers(HttpStatusCode.OK, string.Empty);

        // Act
        var result = await _provider.Tokens.Revoke("old-refresh-token");

        // Assert
        result.Value.ShouldBeOfType<TokenRevoked>();
        _provider.RequestPath.ShouldBe("/revoke");
        string[] fields =
        [
            "token=old-refresh-token",
            "token_type_hint=refresh_token",
            $"client_id={ScriptedProvider.ClientId}",
            $"client_secret={ScriptedProvider.ClientSecret}",
        ];
        _provider.RequestBody.ShouldNotBeNull().Split('&').ShouldBe(fields, ignoreOrder: true);
    }

    [Test]
    public async Task Revoke_ReturnsUnavailable_WhenProviderFails()
    {
        // Arrange
        _provider.Answers(HttpStatusCode.ServiceUnavailable, string.Empty);

        // Act
        var result = await _provider.Tokens.Revoke("old-refresh-token");

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
        _provider.SingleLog.Level.ShouldBe(LogLevel.Warning);
    }

    [Test]
    public async Task Revoke_ReturnsUnavailable_WhenConnectionFails()
    {
        // Arrange
        _provider.Throws(new HttpRequestException("refused"));

        // Act
        var result = await _provider.Tokens.Revoke("old-refresh-token");

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
        _provider.SingleLog.Level.ShouldBe(LogLevel.Warning);
    }

    [Test]
    public async Task Revoke_ReturnsUnavailable_WhenAnswerTakesFiveSeconds()
    {
        // Arrange
        var arrived = _provider.NeverAnswers();
        var revocation = _provider.Tokens.Revoke("old-refresh-token");
        await arrived.WaitAsync(_patience);

        // Act
        _provider.Clock.Advance(TimeSpan.FromSeconds(5));
        var result = await revocation.WaitAsync(_patience);

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
        _provider.SingleLog.Level.ShouldBe(LogLevel.Warning);
    }

    private void AssertLog(LogLevel level, string failureKind, string? errorCode = null)
    {
        _provider.SingleLog.Level.ShouldBe(level);
        _provider.SingleLog.GetStructuredStateValue("FailureKind").ShouldBe(failureKind);
        if (errorCode is not null)
            _provider.SingleLog.GetStructuredStateValue("ErrorCode").ShouldBe(errorCode);
    }

    private static Dictionary<string, object?> Answer(string? idToken, string? refreshToken = "new-refresh-token") =>
        new()
        {
            ["access_token"] = "new-access-token",
            ["refresh_token"] = refreshToken,
            ["id_token"] = idToken,
            ["expires_in"] = 900,
        };
}
