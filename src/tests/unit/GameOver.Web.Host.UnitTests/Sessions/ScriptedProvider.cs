using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using GameOver.Web.Host.Sessions;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Web.Host.UnitTests.Sessions;

// ProviderTokens over an HTTP handler with a scripted answer and a clock that the test moves.
internal sealed class ScriptedProvider : IDisposable
{
    private readonly RSA _key = RSA.Create(2048);
    private readonly RSA _otherKey = RSA.Create(2048);
    private readonly ScriptedHandler _handler = new();
    private readonly HttpClient _client;

    public const string Issuer = "https://issuer.test";
    public const string ClientId = "web-panel-test";
    public const string ClientSecret = "client-secret-55d0";
    public const string Subject = "subject-1c7e";
    public const string ErrorDescription = "private-description-91c4";

    public ScriptedProvider()
    {
        _client = new HttpClient(_handler);
        var options = Substitute.For<IOptionsMonitor<OpenIdConnectOptions>>();
        options.Get("OpenIdConnect").Returns(Options());
        Tokens = new ProviderTokens(options, Clock, new FakeLogger<ProviderTokens>(Logs));
    }

    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    public FakeLogCollector Logs { get; } = new();

    public ProviderTokens Tokens { get; }

    public SessionTokens Old { get; } =
        new("old-access-token", "old-refresh-token", "old-id-token", DateTimeOffset.UtcNow.AddMinutes(4));

    // The path and form fields of the last request.
    public string? RequestPath => _handler.Path;

    public string? RequestBody => _handler.Body;

    // Debug records only add the exception for a developer.
    public FakeLogRecord SingleLog =>
        Logs.GetSnapshot().Where(record => record.Level > LogLevel.Debug).ShouldHaveSingleItem();

    public Task<RenewalResult> Renew() => Tokens.Renew(Old, Subject);

    public void Answers(HttpStatusCode status, string body) =>
        _handler.Answer = _ => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });

    public void Answers(object body) => Answers(HttpStatusCode.OK, JsonSerializer.Serialize(body));

    public void AnswersError(HttpStatusCode status, string error) =>
        Answers(status, JsonSerializer.Serialize(new { error, error_description = ErrorDescription }));

    public void Throws(Exception exception) => _handler.Answer = _ => throw exception;

    // The task completes when the request arrived.
    public Task NeverAnswers()
    {
        TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Answer = async cancellationToken =>
        {
            arrived.SetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new UnreachableException();
        };
        return arrived.Task;
    }

    public string IdToken(IdTokenDefect defect = IdTokenDefect.None)
    {
        var expires = DateTime.UtcNow.AddHours(defect == IdTokenDefect.Expired ? -1 : 1);
        var key = new RsaSecurityKey(defect == IdTokenDefect.Key ? _otherKey : _key) { KeyId = "key-1" };
        return new JsonWebTokenHandler().CreateToken(
            new SecurityTokenDescriptor
            {
                Issuer = defect == IdTokenDefect.Issuer ? "https://evil.test" : Issuer,
                Audience = defect == IdTokenDefect.Audience ? "another-client" : ClientId,
                Claims = new Dictionary<string, object>
                {
                    ["sub"] = defect == IdTokenDefect.Subject ? "another-subject" : Subject,
                },
                NotBefore = expires.AddHours(-1),
                Expires = expires,
                SigningCredentials =
                    defect == IdTokenDefect.NoSignature ? null : new(key, SecurityAlgorithms.RsaSha256),
            }
        );
    }

    public void Dispose()
    {
        _client.Dispose();
        _handler.Dispose();
        _key.Dispose();
        _otherKey.Dispose();
    }

    private OpenIdConnectOptions Options()
    {
        var configuration = new OpenIdConnectConfiguration
        {
            Issuer = Issuer,
            TokenEndpoint = $"{Issuer}/token",
            RevocationEndpoint = $"{Issuer}/revoke",
        };
        configuration.SigningKeys.Add(new RsaSecurityKey(_key) { KeyId = "key-1" });
        var options = new OpenIdConnectOptions
        {
            Authority = Issuer,
            ClientId = ClientId,
            ClientSecret = ClientSecret,
            Backchannel = _client,
            ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration),
        };
        // Sets the audience, as it does in the host.
        new OpenIdConnectPostConfigureOptions(new EphemeralDataProtectionProvider()).PostConfigure(
            "OpenIdConnect",
            options
        );
        return options;
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        public Func<CancellationToken, Task<HttpResponseMessage>> Answer { get; set; } =
            _ => throw new InvalidOperationException("No answer was scripted.");

        public string? Path { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Path = request.RequestUri?.AbsolutePath;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return await Answer(cancellationToken);
        }
    }
}

public enum IdTokenDefect
{
    None,
    Subject,
    Issuer,
    Audience,
    Key,
    Expired,
    NoSignature,
}
