using System.Net;
using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public sealed class ParentTokenRejectionTests
{
    private readonly string _subject = Guid.NewGuid().ToString();
    private ParentTokenTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static IEnumerable<TestCaseData> InvalidRequests()
    {
        foreach (var route in Routes())
        {
            foreach (var problem in Enum.GetValues<TokenProblem>())
                yield return new TestCaseData(route.Method, route.Path, problem);
        }
    }

    private static IEnumerable<TestCaseData> ValidRequests()
    {
        foreach (var route in Routes())
            yield return new TestCaseData(route.Method, route.Path, route.ValidStatus);
    }

    private static (string Method, string Path, HttpStatusCode ValidStatus)[] Routes() =>
        [("GET", "/api/v1/parents/me", HttpStatusCode.NotFound), ("POST", "/api/v1/parents", HttpStatusCode.Created)];

    [SetUp]
    public async Task SetUp() => _host = await ParentTokenTestHost.Create();

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [TestCaseSource(nameof(InvalidRequests))]
    public async Task Request_Returns401_WhenTokenIsInvalid(string method, string path, TokenProblem problem)
    {
        // Arrange
        if (problem is not TokenProblem.Missing)
            _host.UseToken(_host.Issuer.Issue(_subject, shape => Apply(shape, problem)));
        if (problem is TokenProblem.UserInfoSubject)
            _host.Issuer.UserInfoSubject = Guid.NewGuid().ToString();

        // Act
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        using var response = await _host.Client.SendAsync(request, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [TestCaseSource(nameof(ValidRequests))]
    public async Task Request_IsAccepted_WhenAzpIsMissingButClientIdMatches(
        string method,
        string path,
        HttpStatusCode expected
    )
    {
        // Arrange
        _host.UseToken(_host.Issuer.Issue(_subject, shape =>
            {
                shape.AuthorizedParty = null;
                shape.ClientId = TestIssuer.ParentClientId;
            }));

        // Act
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        using var response = await _host.Client.SendAsync(request, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(expected);
    }

    [Test]
    public void ValidAlgorithms_ContainOnlyAsymmetricSignatures_WhenBearerIsConfigured()
    {
        // Arrange
        var options = _host.Factory.Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>();

        // Act
        var algorithms = options.Get(ParentPolicies.Scheme).TokenValidationParameters.ValidAlgorithms;

        // Assert
        algorithms.ShouldBe(
            ["RS256", "RS384", "RS512", "PS256", "PS384", "PS512", "ES256", "ES384", "ES512"],
            ignoreOrder: true
        );
    }

    private void Apply(TokenShape shape, TokenProblem problem)
    {
        switch (problem)
        {
            case TokenProblem.Issuer:
                shape.Issuer = "https://other-issuer.test";
                break;
            case TokenProblem.Audience:
                shape.Audience = "other-audience";
                break;
            case TokenProblem.Expired:
                shape.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-2);
                break;
            case TokenProblem.NotYetValid:
                shape.NotBefore = DateTimeOffset.UtcNow.AddMinutes(2);
                break;
            case TokenProblem.NoSignature:
                shape.Signing = TokenSigning.None;
                break;
            case TokenProblem.Hmac:
                shape.Signing = TokenSigning.Hmac;
                break;
            case TokenProblem.OtherKey:
                shape.Signing = TokenSigning.OtherRsa;
                break;
            case TokenProblem.OtherClient:
                shape.AuthorizedParty = "other-client";
                break;
            case TokenProblem.Device:
                shape.AuthorizedParty = _subject;
                break;
            case TokenProblem.MissingClient:
                shape.AuthorizedParty = null;
                break;
            case TokenProblem.IdTokenNonce:
                shape.Claims["nonce"] = "nonce-value";
                break;
            case TokenProblem.IdTokenAccessTokenHash:
                shape.Claims["at_hash"] = "hash-value";
                break;
            case TokenProblem.Actor:
                shape.Claims["act"] = new Dictionary<string, string> { ["sub"] = "someone" };
                break;
            case TokenProblem.MayAct:
                shape.Claims["may_act"] = new Dictionary<string, string> { ["sub"] = "someone" };
                break;
            case TokenProblem.Missing or TokenProblem.UserInfoSubject:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(problem));
        }
    }

    public enum TokenProblem
    {
        Missing,
        Issuer,
        Audience,
        Expired,
        NotYetValid,
        NoSignature,
        Hmac,
        OtherKey,
        OtherClient,
        Device,
        MissingClient,
        UserInfoSubject,
        IdTokenNonce,
        IdTokenAccessTokenHash,
        Actor,
        MayAct,
    }
}
