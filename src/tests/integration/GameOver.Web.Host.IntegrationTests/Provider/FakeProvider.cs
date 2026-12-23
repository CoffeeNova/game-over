using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;

namespace GameOver.Web.Host.IntegrationTests.Provider;

// An OpenID Connect provider on Kestrel: code flow with PKCE, one-time refresh tokens, revocation, and end session.
// Every sign-in creates a new account, named by GivenName at that moment.
internal sealed class FakeProvider : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ProviderKeys _keys = new();
    private readonly ConcurrentDictionary<string, CodeGrant> _codes = new();
    private readonly ConcurrentDictionary<string, ProviderAccount> _refreshTokens = new();
    private readonly ConcurrentDictionary<string, ProviderAccount> _accessTokens = new();
    private readonly ConcurrentQueue<Uri> _authorizations = new();
    private readonly ConcurrentQueue<string> _renewals = new();
    private readonly ConcurrentQueue<string> _revocations = new();
    private readonly ConcurrentQueue<string> _privateValues = new();
    private int _backchannelCalls;

    public const string ClientId = "web-panel-test";
    public const string ClientSecret = "web-panel-secret";
    public const string PrivateErrorDescription = "private-description-91c4";

    private FakeProvider(WebApplication app)
    {
        _app = app;
    }

    public string Address => _app.Urls.Single();

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public string? GivenName { get; set; } = "Anna";

    // Makes access and refresh tokens this many characters longer.
    public int TokenPadding { get; set; }

    public ProviderFailure Failure { get; set; }

    public bool DiscoveryAvailable { get; set; } = true;

    // Renewals wait for it when set.
    public TaskCompletionSource? HoldRenewals { get; set; }

    public IReadOnlyList<Uri> Authorizations => [.. _authorizations];

    // The refresh tokens sent to the token endpoint.
    public IReadOnlyList<string> Renewals => [.. _renewals];

    public string? NewestRefreshToken { get; private set; }

    public IReadOnlyList<string> Revocations => [.. _revocations];

    // Requests of the host, without the browser's own ones.
    public int BackchannelCalls => _backchannelCalls;

    // Everything that must never reach a log: codes, tokens, and account data.
    public IReadOnlyList<string> PrivateValues => [.. _privateValues];

    public static async Task<FakeProvider> Start()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var provider = new FakeProvider(builder.Build());
        provider.MapEndpoints();
        await provider._app.StartAsync();
        return provider;
    }

    public string SubjectOf(string accessToken) => _accessTokens[accessToken].Subject;

    public async ValueTask DisposeAsync()
    {
        HoldRenewals?.TrySetResult();
        await _app.DisposeAsync();
        _keys.Dispose();
    }

    private void MapEndpoints()
    {
        _app.MapGet("/authorize", Authorize);
        _app.MapGet("/end_session", EndSession);
        var backchannel = _app.MapGroup(string.Empty);
        backchannel.AddEndpointFilter(
            (context, next) =>
            {
                Interlocked.Increment(ref _backchannelCalls);
                return next(context);
            }
        );
        backchannel.MapGet("/.well-known/openid-configuration", Discovery);
        backchannel.MapGet("/keys", () => Results.Json(_keys.PublicKeys()));
        backchannel.MapPost("/token", Token);
        backchannel.MapGet("/userinfo", UserInfo);
        backchannel.MapPost("/revoke", Revoke);
    }

    private IResult Discovery() =>
        DiscoveryAvailable
            ? Results.Json(
                new
                {
                    issuer = Address,
                    authorization_endpoint = $"{Address}/authorize",
                    token_endpoint = $"{Address}/token",
                    userinfo_endpoint = $"{Address}/userinfo",
                    jwks_uri = $"{Address}/keys",
                    revocation_endpoint = $"{Address}/revoke",
                    end_session_endpoint = $"{Address}/end_session",
                }
            )
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

    private IResult Authorize(HttpRequest request)
    {
        _authorizations.Enqueue(new Uri($"{Address}{request.Path}{request.QueryString}"));
        Dictionary<string, string?> answer = new() { ["state"] = request.Query["state"] };
        if (Failure == ProviderFailure.RefuseAuthorization)
        {
            answer["error"] = "access_denied";
            answer["error_description"] = PrivateErrorDescription;
        }
        else
        {
            answer["code"] = CreateCode(request.Query);
        }

        return Results.Redirect(QueryHelpers.AddQueryString(request.Query["redirect_uri"].ToString(), answer));
    }

    private static IResult EndSession(HttpRequest request) =>
        Results.Redirect(
            QueryHelpers.AddQueryString(
                request.Query["post_logout_redirect_uri"].ToString(),
                "state",
                request.Query["state"].ToString()
            )
        );

    private string CreateCode(IQueryCollection query)
    {
        var code = Private(ProviderKeys.Opaque("code"));
        _codes[code] = new CodeGrant(
            CreateAccount(),
            query["nonce"].ToString(),
            query["code_challenge"].ToString(),
            query["scope"].ToString().Split(' ').Contains("offline_access")
        );
        return code;
    }

    private ProviderAccount CreateAccount() =>
        new(
            Private($"subject-{Guid.NewGuid():N}"),
            GivenName is null ? null : Private(GivenName),
            Private($"family-{Guid.NewGuid():N}"),
            Private($"{Guid.NewGuid():N}@parents.test")
        );

    private async Task<IResult> Token(HttpRequest request)
    {
        var form = await request.ReadFormAsync();
        if (Failure == ProviderFailure.Unavailable)
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        if (form["client_id"] != ClientId || form["client_secret"] != ClientSecret)
            return Error("invalid_client");

        return form["grant_type"] == "refresh_token"
            ? await Renew(form["refresh_token"].ToString())
            : Redeem(form["code"].ToString(), form["code_verifier"].ToString());
    }

    private IResult Redeem(string code, string verifier)
    {
        if (!_codes.TryRemove(code, out var grant) || !Matches(grant.Challenge, verifier))
            return Error("invalid_grant");

        var refreshAllowed = grant.OfflineAccess && Failure != ProviderFailure.NoRefreshToken;
        return Results.Json(Issue(grant.Account, grant.Nonce, refreshAllowed));
    }

    private async Task<IResult> Renew(string refreshToken)
    {
        _renewals.Enqueue(refreshToken);
        if (HoldRenewals is { } hold)
            await hold.Task;

        if (Failure == ProviderFailure.RefuseRenewal || !_refreshTokens.TryRemove(refreshToken, out var account))
            return Error("invalid_request");

        return Results.Json(Issue(account, nonce: null, refreshAllowed: true));
    }

    private Dictionary<string, object> Issue(ProviderAccount account, string? nonce, bool refreshAllowed)
    {
        var accessToken = Private(ProviderKeys.Opaque("access", TokenPadding));
        _accessTokens[accessToken] = account;
        Dictionary<string, object> answer = new()
        {
            ["access_token"] = accessToken,
            ["token_type"] = "Bearer",
            ["expires_in"] = (int)AccessTokenLifetime.TotalSeconds,
            ["id_token"] = Private(_keys.IdToken(Address, ClientId, account, nonce)),
        };
        if (refreshAllowed)
            answer["refresh_token"] = IssueRefreshToken(account);

        return answer;
    }

    private string IssueRefreshToken(ProviderAccount account)
    {
        var refreshToken = Private(ProviderKeys.Opaque("refresh", TokenPadding));
        _refreshTokens[refreshToken] = account;
        NewestRefreshToken = refreshToken;
        return refreshToken;
    }

    private IResult UserInfo(HttpRequest request)
    {
        var account = _accessTokens[request.Headers.Authorization.ToString()["Bearer ".Length..]];
        Dictionary<string, string> claims = new()
        {
            ["sub"] = account.Subject,
            ["email"] = account.Email,
            ["family_name"] = account.FamilyName,
        };
        if (account.GivenName is not null)
            claims["given_name"] = account.GivenName;

        return Results.Json(claims);
    }

    private async Task<IResult> Revoke(HttpRequest request)
    {
        var form = await request.ReadFormAsync();
        var token = form["token"].ToString();
        _revocations.Enqueue(token);
        if (Failure == ProviderFailure.RefuseRevocation)
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        _refreshTokens.TryRemove(token, out _);
        return Results.Ok();
    }

    private static IResult Error(string code) =>
        Results.Json(
            new { error = code, error_description = PrivateErrorDescription },
            statusCode: StatusCodes.Status400BadRequest
        );

    private static bool Matches(string challenge, string verifier) =>
        challenge == WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    private string Private(string value)
    {
        _privateValues.Enqueue(value);
        return value;
    }

    private sealed record CodeGrant(ProviderAccount Account, string Nonce, string Challenge, bool OfflineAccess);
}
