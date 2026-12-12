using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Application.Parents.Provider;
using GameOver.Identity.Infrastructure.Parents;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal sealed class ZitadelAccounts : IIdentityProviderAccounts
{
    private const int MaxSessionRounds = 10;

    private readonly IHttpClientFactory _clients;
    private readonly IOptions<IdentityProviderOptions> _options;
    private readonly ZitadelManagementTokens _tokens;

    public ZitadelAccounts(
        IHttpClientFactory clients,
        IOptions<IdentityProviderOptions> options,
        ZitadelManagementTokens tokens
    )
    {
        _clients = clients;
        _options = options;
        _tokens = tokens;
    }

    public async Task DeleteAccount(ProviderAccount account, CancellationToken cancellationToken)
    {
        CheckIssuer(account);
        using var request = await Request(
            HttpMethod.Delete,
            $"/v2/users/{EscapePathSegment(account.Subject)}",
            cancellationToken
        );
        using var response = await Send(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.NotFound)
            EnsureSuccess(response);
    }

    public async Task EndSessions(ProviderAccount account, CancellationToken cancellationToken)
    {
        CheckIssuer(account);
        for (var round = 0; round < MaxSessionRounds; round++)
        {
            var sessions = await SearchSessions(account.Subject, cancellationToken);
            if (sessions.Count == 0)
                return;
            foreach (var session in sessions)
                await DeleteSession(session, cancellationToken);
        }
        var remaining = await SearchSessions(account.Subject, cancellationToken);
        if (remaining.Count > 0)
        {
            throw new InvalidOperationException(
                "Identity provider session search exceeded the maximum number of rounds."
            );
        }
    }

    internal static void EnsureSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Identity provider request failed with status {(int)response.StatusCode}.");
    }

    private void CheckIssuer(ProviderAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        var authority = _options.Value.Authority.AbsoluteUri.TrimEnd('/');
        if (!string.Equals(account.Issuer, authority, StringComparison.Ordinal))
            throw new InvalidOperationException("Identity provider issuer does not match the configured authority.");
    }

    private async Task<List<string>> SearchSessions(string subject, CancellationToken cancellationToken)
    {
        using var request = await Request(HttpMethod.Post, "/v2/sessions/search", cancellationToken);
        request.Content = JsonContent.Create(new { queries = new[] { new { userIdQuery = new { id = subject } } } });
        using var response = await Send(request, cancellationToken);
        EnsureSuccess(response);
        await using var content = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
        if (!document.RootElement.TryGetProperty("sessions", out var sessions))
            return [];
        return
        [
            .. sessions
                .EnumerateArray()
                .Select(session =>
                    session.GetProperty("id").GetString() ?? throw new JsonException("Session ID is missing.")
                ),
        ];
    }

    private async Task DeleteSession(string session, CancellationToken cancellationToken)
    {
        using var request = await Request(
            HttpMethod.Delete,
            $"/v2/sessions/{EscapePathSegment(session)}",
            cancellationToken
        );
        request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        using var response = await Send(request, cancellationToken);
        EnsureSuccess(response);
    }

    private async Task<HttpRequestMessage> Request(HttpMethod method, string path, CancellationToken cancellationToken)
    {
        var token = await _tokens.Get(cancellationToken);
        var authority = _options.Value.Authority.AbsoluteUri.TrimEnd('/');
        var request = new HttpRequestMessage(method, $"{authority}{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private Task<HttpResponseMessage> Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
        _clients.CreateClient(IdentityProviderHttpClient.Name).SendAsync(request, cancellationToken);

    private static string EscapePathSegment(string identifier)
    {
        if (identifier is "." or "..")
            throw new ArgumentException("Identity provider identifier cannot be a dot segment.", nameof(identifier));
        return Uri.EscapeDataString(identifier);
    }
}
