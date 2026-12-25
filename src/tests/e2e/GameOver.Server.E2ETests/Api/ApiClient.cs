using System.Net.Http.Headers;

namespace GameOver.Server.E2ETests.Api;

internal sealed class ApiClient
{
    private readonly HttpClient _http;
    private readonly Uri _baseUrl;

    public ApiClient(HttpClient http, Uri baseUrl)
    {
        _http = http;
        _baseUrl = baseUrl;
    }

    public async Task<ApiReply> Send(ApiRequest request, CancellationToken cancellationToken)
    {
        using var message = CreateMessage(request);
        using var response = await _http.SendAsync(message, cancellationToken);
        return new ApiReply(
            response.StatusCode,
            response.Headers.Location?.OriginalString,
            response.Headers.RetryAfter is not null,
            await response.Content.ReadAsStringAsync(cancellationToken)
        )
        {
            ETag = response.Headers.ETag?.ToString(),
        };
    }

    public Task<ApiReply> Get(string path, string accessToken, CancellationToken cancellationToken) =>
        Send(new ApiRequest(HttpMethod.Get, path) { AccessToken = accessToken }, cancellationToken);

    public Task<ApiReply> Post(string path, string accessToken, object? body, CancellationToken cancellationToken) =>
        Send(new ApiRequest(HttpMethod.Post, path) { AccessToken = accessToken, Body = body }, cancellationToken);

    public Task<ApiReply> Put(string path, string accessToken, object? body, CancellationToken cancellationToken) =>
        Send(new ApiRequest(HttpMethod.Put, path) { AccessToken = accessToken, Body = body }, cancellationToken);

    public Task<ApiReply> Delete(string path, string accessToken, CancellationToken cancellationToken) =>
        Send(new ApiRequest(HttpMethod.Delete, path) { AccessToken = accessToken }, cancellationToken);

    private HttpRequestMessage CreateMessage(ApiRequest request)
    {
        var message = new HttpRequestMessage(request.Method, new Uri(_baseUrl, request.Path));
        if (request.AccessToken is { } token)
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (request.ClientAddress is { } address)
            message.Headers.Add("X-Forwarded-For", address);
        if (request.IfMatch is { } tag)
            message.Headers.Add("If-Match", tag);
        if (request.Body is { } body)
            message.Content = JsonContent.Create(body);
        return message;
    }
}
