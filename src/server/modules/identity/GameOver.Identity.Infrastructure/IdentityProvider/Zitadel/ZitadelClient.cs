using System.Net;
using GameOver.BuildingBlocks.Infrastructure.Http;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Infrastructure.IdentityProvider.Zitadel.Models;
using GameOver.Identity.Infrastructure.Parents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal sealed class ZitadelClient
{
    private readonly ApiClient _api;
    private readonly IOptions<IdentityProviderOptions> _options;
    private readonly ZitadelManagementTokens _tokens;

    public ZitadelClient(
        [FromKeyedServices(IdentityProviderHttpClient.Management)] ApiClient api,
        IOptions<IdentityProviderOptions> options,
        ZitadelManagementTokens tokens
    )
    {
        _api = api;
        _options = options;
        _tokens = tokens;
    }

    public async Task DeleteUser(string userId, CancellationToken cancellationToken)
    {
        var uri = Endpoint($"/v2/users/{EscapePathSegment(userId)}");
        var request = new ApiRequest
        {
            Method = HttpMethod.Delete,
            Uri = uri,
            Operation = "zitadel.users.delete",
            BearerToken = await _tokens.Get(cancellationToken),
            AcceptedStatuses = [HttpStatusCode.NotFound],
        };
        await _api.Send(request, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> SearchSessions(string userId, CancellationToken cancellationToken)
    {
        var body = new SessionSearchRequest([new SessionQuery(new UserIdQuery(userId))]);
        var request = new ApiRequest
        {
            Method = HttpMethod.Post,
            Uri = Endpoint("/v2/sessions/search"),
            Operation = "zitadel.sessions.search",
            BearerToken = await _tokens.Get(cancellationToken),
            Content = ApiContent.Json(body, ZitadelJsonContext.Default.SessionSearchRequest),
            Retryable = true,
        };
        var response = await _api.Send(request, ZitadelJsonContext.Default.SessionSearchResponse, cancellationToken);
        return [.. (response.Sessions ?? []).Select(session => session.Id ?? throw MissingSessionId(request))];
    }

    public async Task DeleteSession(string sessionId, CancellationToken cancellationToken)
    {
        var uri = Endpoint($"/v2/sessions/{EscapePathSegment(sessionId)}");
        var request = new ApiRequest
        {
            Method = HttpMethod.Delete,
            Uri = uri,
            Operation = "zitadel.sessions.delete",
            BearerToken = await _tokens.Get(cancellationToken),
            Content = ApiContent.EmptyJsonObject,
            AcceptedStatuses = [HttpStatusCode.NotFound],
        };
        await _api.Send(request, cancellationToken);
    }

    private static ExternalApiException MissingSessionId(ApiRequest request) =>
        new(
            IdentityProviderHttpClient.Management,
            request.Method,
            request.Operation,
            HttpStatusCode.OK,
            "session has no id"
        );

    private static string EscapePathSegment(string identifier)
    {
        if (identifier is "." or "..")
            throw new ArgumentException("Identity provider identifier cannot be a dot segment.", nameof(identifier));
        return Uri.EscapeDataString(identifier);
    }

    private Uri Endpoint(string path) => new($"{_options.Value.Authority.AbsoluteUri.TrimEnd('/')}{path}");
}
