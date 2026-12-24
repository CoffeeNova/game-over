using System.Net;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Web.Host.Sessions;

// Never retries (ADR-0016, Token renewal).
internal sealed class ProviderTokenClient : IProviderTokenClient
{
    private static readonly TimeSpan _renewalTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _revocationTimeout = TimeSpan.FromSeconds(5);

    private readonly IOptionsMonitor<OpenIdConnectOptions> _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ProviderTokenClient> _logger;

    public ProviderTokenClient(
        IOptionsMonitor<OpenIdConnectOptions> options,
        TimeProvider time,
        ILogger<ProviderTokenClient> logger
    )
    {
        _options = options;
        _time = time;
        _logger = logger;
    }

    public async Task<RenewalResult> Renew(SessionTokens tokens, string subject)
    {
        Dictionary<string, string> form = new()
        {
            [OpenIdConnectParameterNames.GrantType] = OpenIdConnectGrantTypes.RefreshToken,
            [OpenIdConnectParameterNames.RefreshToken] = tokens.RefreshToken,
        };
        var answer = await Send(form, configuration => configuration.TokenEndpoint, _renewalTimeout);
        return answer switch
        {
            null => Unavailable(RenewalFailureKind.Unavailable),
            { Status: HttpStatusCode.OK } => await ReadTokens(TokenAnswer.Parse(answer.Body), tokens, subject),
            { Status: HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError } => Unavailable(
                RenewalFailureKind.Unavailable
            ),
            _ => ReadError(answer.Status, TokenAnswer.Parse(answer.Body)?.Error),
        };
    }

    public async Task<RevocationResult> Revoke(string refreshToken)
    {
        Dictionary<string, string> form = new()
        {
            ["token"] = refreshToken,
            ["token_type_hint"] = OpenIdConnectParameterNames.RefreshToken,
        };
        var answer = await Send(form, configuration => configuration.RevocationEndpoint, _revocationTimeout);
        if (answer?.Status == HttpStatusCode.OK)
            return new TokenRevoked();

        _logger.LogWarning("The refresh token of an ended session was not revoked, status {Status}", answer?.Status);
        return new ProviderUnavailableError();
    }

    private OpenIdConnectOptions Options => _options.Get(AuthenticationSchemes.OpenIdConnect);

    // Null when the provider did not answer.
    private async Task<ProviderAnswer?> Send(
        Dictionary<string, string> form,
        Func<OpenIdConnectConfiguration, string> endpoint,
        TimeSpan limit
    )
    {
        var options = Options;
        form[OpenIdConnectParameterNames.ClientId] = options.ClientId!;
        form[OpenIdConnectParameterNames.ClientSecret] = options.ClientSecret!;
        using var timeout = new CancellationTokenSource(limit, _time);
        try
        {
            return await Post(options, form, endpoint, timeout.Token);
        }
        // InvalidOperationException: the discovery document is not available, or it has no such endpoint.
        catch (Exception exception)
            when (exception is HttpRequestException or OperationCanceledException or InvalidOperationException)
        {
            _logger.LogDebug(exception, "The identity provider did not answer.");
            return null;
        }
    }

    private static async Task<ProviderAnswer> Post(
        OpenIdConnectOptions options,
        Dictionary<string, string> form,
        Func<OpenIdConnectConfiguration, string> endpoint,
        CancellationToken cancellationToken
    )
    {
        var configuration = await options.ConfigurationManager!.GetConfigurationAsync(cancellationToken);
        using var content = new FormUrlEncodedContent(form);
        using var response = await options.Backchannel.PostAsync(endpoint(configuration), content, cancellationToken);
        return new ProviderAnswer(response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private async Task<RenewalResult> ReadTokens(TokenAnswer? answer, SessionTokens old, string subject)
    {
        if (answer is not { AccessToken.Length: > 0, ExpiresIn: > 0 and var lifetime })
            return Unavailable(RenewalFailureKind.UnreadableAnswer);

        // The same token again would be used twice, which a provider that rotates tokens refuses.
        if (string.IsNullOrEmpty(answer.RefreshToken) || answer.RefreshToken == old.RefreshToken)
            return Misconfigured(RenewalFailureKind.NoNewRefreshToken, errorCode: null);

        if (answer.IdToken is not null && !await IsValid(answer.IdToken, subject))
        {
            _logger.LogWarning("Token renewal failed: {FailureKind}", RenewalFailureKind.InvalidIdToken);
            return new SessionRefusedError();
        }

        var expiresAt = _time.GetUtcNow().AddSeconds(lifetime);
        return new SessionTokens(answer.AccessToken, answer.RefreshToken, answer.IdToken ?? old.IdToken, expiresAt);
    }

    private RenewalResult ReadError(HttpStatusCode status, string? error)
    {
        if (error is null)
            return Unavailable(RenewalFailureKind.UnreadableAnswer);

        if (status != HttpStatusCode.BadRequest || error is not ("invalid_grant" or "invalid_request"))
            return Misconfigured(RenewalFailureKind.UnexpectedError, ProviderErrorCode.ForLog(error));

        _logger.LogInformation(
            "Token renewal failed: {FailureKind}, provider error {ErrorCode}",
            RenewalFailureKind.Refused,
            error
        );
        return new SessionRefusedError();
    }

    private async Task<bool> IsValid(string idToken, string subject)
    {
        var options = Options;
        var parameters = options.TokenValidationParameters.Clone();
        parameters.ConfigurationManager = (BaseConfigurationManager)options.ConfigurationManager!;
        var result = await options.TokenHandler.ValidateTokenAsync(idToken, parameters);
        if (result.Exception is SecurityTokenSignatureKeyNotFoundException)
            result = await ValidateWithNewKeys(idToken, parameters);

        return result is { IsValid: true, SecurityToken: JsonWebToken token } && token.Subject == subject;
    }

    // The handler's configuration manager refreshes in the background, so it can still answer with the old keys. The
    // refresh token is used up by now, so this renewal must not fail for that.
    private async Task<TokenValidationResult> ValidateWithNewKeys(string idToken, TokenValidationParameters parameters)
    {
        var options = Options;
        using var timeout = new CancellationTokenSource(_renewalTimeout, _time);
        var retriever = new HttpDocumentRetriever(options.Backchannel) { RequireHttps = options.RequireHttpsMetadata };
        try
        {
            var configuration = await OpenIdConnectConfigurationRetriever.GetAsync(
                options.MetadataAddress,
                retriever,
                timeout.Token
            );
            parameters.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            // The token is then validated with the old keys again and refused.
            _logger.LogDebug(exception, "The new signing keys of the identity provider could not be loaded.");
        }

        return await options.TokenHandler.ValidateTokenAsync(idToken, parameters);
    }

    private ProviderUnavailableError Unavailable(RenewalFailureKind kind)
    {
        _logger.LogWarning("Token renewal failed: {FailureKind}", kind);
        return new ProviderUnavailableError();
    }

    // Repeats on every renewal until somebody changes the settings of the host or the provider.
    private ProviderUnavailableError Misconfigured(RenewalFailureKind kind, string? errorCode)
    {
        _logger.LogError("Token renewal failed: {FailureKind}, provider error {ErrorCode}", kind, errorCode);
        return new ProviderUnavailableError();
    }

    private sealed record ProviderAnswer(HttpStatusCode Status, string Body);
}
