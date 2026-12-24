using System.Collections.Concurrent;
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

// ProviderTokenClient over an HTTP handler with a scripted answer and a clock that the test moves.
internal sealed class ScriptedProvider : IDisposable
{
    private readonly RSA _key = RSA.Create(2048);
    private readonly RSA _otherKey = RSA.Create(2048);
    private readonly ScriptedHandler _handler = new();
    private readonly HttpClient _client;
    private readonly bool _rotatesKeys;
    private bool _scriptsFirstLoad;
    private readonly ConcurrentDictionary<string, bool> _requestedPaths = [];
    private readonly ConcurrentDictionary<
        string,
        Func<CancellationToken, Task<HttpResponseMessage>>
    > _documentAnswers = [];

    public const string Issuer = "https://issuer.test";
    private const string MetadataAddress = $"{Issuer}/.well-known/openid-configuration";
    public const string ClientId = "web-panel-test";
    public const string ClientSecret = "client-secret-55d0";
    public const string Subject = "subject-1c7e";
    public const string ErrorDescription = "private-description-91c4";

    public ScriptedProvider(bool rotatesKeys = false)
    {
        _rotatesKeys = rotatesKeys;
        _handler.Document = Document;
        _client = new HttpClient(_handler);
        var options = Substitute.For<IOptionsMonitor<OpenIdConnectOptions>>();
        options.Get("OpenIdConnect").Returns(Options(rotatesKeys));
        Tokens = new ProviderTokenClient(options, Clock, new FakeLogger<ProviderTokenClient>(Logs));
    }

    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    public FakeLogCollector Logs { get; } = new();

    public ProviderTokenClient Tokens { get; }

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
        _handler.Answer = _ => Task.FromResult(Response(status, body));

    public void Answers(object body) => Answers(HttpStatusCode.OK, JsonSerializer.Serialize(body));

    public void AnswersError(HttpStatusCode status, string error) =>
        Answers(status, JsonSerializer.Serialize(new { error, error_description = ErrorDescription }));

    public void AnswersAfter(TimeSpan delay, object body) =>
        _handler.Answer = _ =>
        {
            Clock.Advance(delay);
            return Task.FromResult(Response(HttpStatusCode.OK, JsonSerializer.Serialize(body)));
        };

    // With rotating keys it applies from the second request of a discovery path, so that the first load succeeds.
    public void ReloadAnswers(string path, HttpStatusCode status, string body) =>
        _documentAnswers[path] = _ => Task.FromResult(Response(status, body));

    // The task completes when the request arrived.
    public Task DocumentNeverArrives(string path)
    {
        TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _documentAnswers[path] = Hang(arrived);
        return arrived.Task;
    }

    public Task FirstLoadNeverArrives(string path)
    {
        _scriptsFirstLoad = true;
        return DocumentNeverArrives(path);
    }

    public void Throws(Exception exception) => _handler.Answer = _ => throw exception;

    // The task completes when the request arrived.
    public Task NeverAnswers()
    {
        TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Answer = Hang(arrived);
        return arrived.Task;
    }

    public string IdToken(IdTokenDefect defect = IdTokenDefect.None)
    {
        var key = defect == IdTokenDefect.Key ? _otherKey : _key;
        return CreateIdToken(defect, new RsaSecurityKey(key) { KeyId = "key-1" });
    }

    public string IdTokenSignedWithNextKey() =>
        CreateIdToken(IdTokenDefect.None, new RsaSecurityKey(_otherKey) { KeyId = "key-2" });

    private static string CreateIdToken(IdTokenDefect defect, SecurityKey key)
    {
        var expires = DateTime.UtcNow.AddHours(defect == IdTokenDefect.Expired ? -1 : 1);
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

    private OpenIdConnectOptions Options(bool rotatesKeys)
    {
        var options = new OpenIdConnectOptions
        {
            Authority = Issuer,
            ClientId = ClientId,
            ClientSecret = ClientSecret,
            Backchannel = _client,
            MetadataAddress = MetadataAddress,
            ConfigurationManager = Manager(rotatesKeys),
        };
        // Sets the audience, as it does in the host.
        new OpenIdConnectPostConfigureOptions(new EphemeralDataProtectionProvider()).PostConfigure(
            "OpenIdConnect",
            options
        );
        return options;
    }

    private IConfigurationManager<OpenIdConnectConfiguration> Manager(bool rotatesKeys) =>
        rotatesKeys
            ? new ConfigurationManager<OpenIdConnectConfiguration>(
                MetadataAddress,
                new OpenIdConnectConfigurationRetriever(),
                new HttpDocumentRetriever(_client)
            )
            : new StaticConfigurationManager<OpenIdConnectConfiguration>(Configuration());

    private OpenIdConnectConfiguration Configuration()
    {
        var configuration = new OpenIdConnectConfiguration
        {
            Issuer = Issuer,
            TokenEndpoint = $"{Issuer}/token",
            RevocationEndpoint = $"{Issuer}/revoke",
        };
        configuration.SigningKeys.Add(new RsaSecurityKey(_key) { KeyId = "key-1" });
        return configuration;
    }

    private static Func<CancellationToken, Task<HttpResponseMessage>> Hang(TaskCompletionSource arrived) =>
        async cancellationToken =>
        {
            arrived.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new UnreachableException();
        };

    // Null for a path that is not a discovery document.
    private Task<HttpResponseMessage>? Document(string path, CancellationToken cancellationToken)
    {
        var isReload = !_requestedPaths.TryAdd(path, true);
        if ((isReload || !_rotatesKeys || _scriptsFirstLoad) && _documentAnswers.TryGetValue(path, out var answer))
            return answer(cancellationToken);

        return DocumentBody(path, isReload) is { } body ? Task.FromResult(Response(HttpStatusCode.OK, body)) : null;
    }

    private string? DocumentBody(string path, bool isReload) =>
        path switch
        {
            "/.well-known/openid-configuration" => JsonSerializer.Serialize(
                new
                {
                    issuer = Issuer,
                    token_endpoint = $"{Issuer}/token",
                    jwks_uri = $"{Issuer}/keys",
                }
            ),
            "/keys" => isReload ? Keys(_otherKey, "key-2") : Keys(_key, "key-1"),
            _ => null,
        };

    private static HttpResponseMessage Response(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body) };

    private static string Keys(RSA key, string id)
    {
        var parameters = key.ExportParameters(includePrivateParameters: false);
        var jwk = new
        {
            kty = "RSA",
            use = "sig",
            kid = id,
            n = Base64UrlEncoder.Encode(parameters.Modulus),
            e = Base64UrlEncoder.Encode(parameters.Exponent),
        };
        return JsonSerializer.Serialize(new { keys = new[] { jwk } });
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        public Func<CancellationToken, Task<HttpResponseMessage>> Answer { get; set; } =
            _ => throw new InvalidOperationException("No answer was scripted.");

        public Func<string, CancellationToken, Task<HttpResponseMessage>?> Document { get; set; } = (_, _) => null;

        public string? Path { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            if (Document(request.RequestUri!.AbsolutePath, cancellationToken) is { } document)
                return await document;

            Path = request.RequestUri.AbsolutePath;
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
