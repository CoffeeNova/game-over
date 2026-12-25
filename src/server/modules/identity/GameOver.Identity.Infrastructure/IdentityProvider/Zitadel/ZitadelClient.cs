using System.Net;
using GameOver.BuildingBlocks.Infrastructure.Http;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Infrastructure.IdentityProvider.Zitadel.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

// Endpoints of Zitadel v4.22: user service v2, session service v2, and management v1 for the caller's organization.
internal sealed class ZitadelClient : IZitadelClient
{
    private readonly IApiClient _api;
    private readonly IOptions<IdentityProviderOptions> _options;
    private readonly IZitadelManagementTokens _tokens;
    private string? _organizationId;

    private const string NoId = "response has no id";

    public ZitadelClient(
        [FromKeyedServices(IdentityProviderHttpClient.Management)] IApiClient api,
        IOptions<IdentityProviderOptions> options,
        IZitadelManagementTokens tokens
    )
    {
        _api = api;
        _options = options;
        _tokens = tokens;
    }

    public async Task DeleteUser(string userId, CancellationToken cancellationToken)
    {
        var path = $"/v2/users/{ZitadelPaths.Segment(userId)}";
        var request = await Request(HttpMethod.Delete, path, "zitadel.users.delete", cancellationToken);
        await _api.Send(request with { AcceptedStatuses = [HttpStatusCode.NotFound] }, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> SearchSessions(string userId, CancellationToken cancellationToken)
    {
        var body = new SessionSearchRequest([new SessionQuery(new UserIdQuery(userId))]);
        var request = await Request(
            HttpMethod.Post,
            "/v2/sessions/search",
            "zitadel.sessions.search",
            cancellationToken
        );
        request = request with
        {
            Content = ApiContent.Json(body, ZitadelJsonContext.Default.SessionSearchRequest),
            Retryable = true,
        };
        var response = await _api.Send(request, ZitadelJsonContext.Default.SessionSearchResponse, cancellationToken);
        return
        [
            .. (response.Sessions ?? []).Select(session =>
                session.Id ?? throw _api.InvalidResponse(request, "session has no id")
            ),
        ];
    }

    public async Task DeleteSession(string sessionId, CancellationToken cancellationToken)
    {
        var path = $"/v2/sessions/{ZitadelPaths.Segment(sessionId)}";
        var request = await Request(HttpMethod.Delete, path, "zitadel.sessions.delete", cancellationToken);
        request = request with { Content = ApiContent.EmptyJsonObject, AcceptedStatuses = [HttpStatusCode.NotFound] };
        await _api.Send(request, cancellationToken);
    }

    // The organization of the service account; device machine users live there. It never changes, so it is kept.
    public async Task<string> GetOrganizationId(CancellationToken cancellationToken)
    {
        if (_organizationId is not null)
            return _organizationId;

        var request = await Request(HttpMethod.Get, "/management/v1/orgs/me", "zitadel.orgs.me", cancellationToken);
        var response = await _api.Send(request, ZitadelJsonContext.Default.OrganizationResponse, cancellationToken);
        _organizationId = response.Org?.Id ?? throw _api.InvalidResponse(request, NoId);
        return _organizationId;
    }

    public async Task<UserItem?> GetUser(string userId, CancellationToken cancellationToken)
    {
        var path = $"/v2/users/{ZitadelPaths.Segment(userId)}";
        var request = await Request(HttpMethod.Get, path, "zitadel.users.get", cancellationToken);
        try
        {
            var response = await _api.Send(request, ZitadelJsonContext.Default.UserResponse, cancellationToken);
            return response.User ?? throw _api.InvalidResponse(request, "response has no user");
        }
        // A missing user is an answer, not a failure; the typed send cannot accept a status.
        catch (ExternalApiException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<bool> CreateUser(CreateUserRequest request, CancellationToken cancellationToken)
    {
        var apiRequest = await Request(HttpMethod.Post, "/v2/users/new", "zitadel.users.create", cancellationToken);
        apiRequest = apiRequest with
        {
            Content = ApiContent.Json(request, ZitadelJsonContext.Default.CreateUserRequest),
            AcceptedStatuses = [HttpStatusCode.Conflict],
        };
        return await _api.Send(apiRequest, cancellationToken) != HttpStatusCode.Conflict;
    }

    public async Task SetUserMetadata(string userId, SetMetadataRequest request, CancellationToken cancellationToken)
    {
        var path = $"/v2/users/{ZitadelPaths.Segment(userId)}/metadata";
        var apiRequest = await Request(HttpMethod.Post, path, "zitadel.users.metadata.set", cancellationToken);
        apiRequest = apiRequest with
        {
            Content = ApiContent.Json(request, ZitadelJsonContext.Default.SetMetadataRequest),
            Retryable = true,
        };
        await _api.Send(apiRequest, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListUserKeyIds(string userId, CancellationToken cancellationToken)
    {
        var body = new KeySearchRequest([new KeyFilter(new IdFilter(userId))]);
        var request = await Request(HttpMethod.Post, "/v2/users/keys/search", "zitadel.keys.search", cancellationToken);
        request = request with
        {
            Content = ApiContent.Json(body, ZitadelJsonContext.Default.KeySearchRequest),
            Retryable = true,
        };
        var response = await _api.Send(request, ZitadelJsonContext.Default.KeySearchResponse, cancellationToken);
        return [.. (response.Result ?? []).Select(key => key.Id ?? throw _api.InvalidResponse(request, NoId))];
    }

    public async Task RemoveUserKey(string userId, string keyId, CancellationToken cancellationToken)
    {
        var path = $"/v2/users/{ZitadelPaths.Segment(userId)}/keys/{ZitadelPaths.Segment(keyId)}";
        var request = await Request(HttpMethod.Delete, path, "zitadel.keys.remove", cancellationToken);
        await _api.Send(request with { AcceptedStatuses = [HttpStatusCode.NotFound] }, cancellationToken);
    }

    public async Task<string> AddUserKey(string userId, AddKeyRequest request, CancellationToken cancellationToken)
    {
        var path = $"/v2/users/{ZitadelPaths.Segment(userId)}/keys";
        var apiRequest = await Request(HttpMethod.Post, path, "zitadel.keys.add", cancellationToken);
        apiRequest = apiRequest with { Content = ApiContent.Json(request, ZitadelJsonContext.Default.AddKeyRequest) };
        var response = await _api.Send(apiRequest, ZitadelJsonContext.Default.AddKeyResponse, cancellationToken);
        return response.KeyId ?? throw _api.InvalidResponse(apiRequest, NoId);
    }

    public async Task<bool> DeactivateUser(string userId, CancellationToken cancellationToken)
    {
        var path = $"/v2/users/{ZitadelPaths.Segment(userId)}/deactivate";
        var request = await Request(HttpMethod.Post, path, "zitadel.users.deactivate", cancellationToken);
        request = request with
        {
            Content = ApiContent.EmptyJsonObject,
            AcceptedStatuses = [HttpStatusCode.BadRequest, HttpStatusCode.NotFound],
        };
        return await _api.Send(request, cancellationToken) != HttpStatusCode.BadRequest;
    }

    private async Task<ApiRequest> Request(
        HttpMethod method,
        string path,
        string operation,
        CancellationToken cancellationToken
    ) =>
        new()
        {
            Method = method,
            Uri = new Uri($"{_options.Value.Issuer}{path}"),
            Operation = operation,
            BearerToken = await _tokens.Get(cancellationToken),
        };
}
