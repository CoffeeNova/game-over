using System.Net;
using System.Text.Json.Nodes;

internal sealed class ApiClient : IDisposable
{
    private readonly HttpClient _http;

    public ApiClient(string? token = null) => _http = LocalHttp.Create(ApiHost.ApiUrl, token);

    public Task<JsonReply> Get(string path, CancellationToken cancellationToken) =>
        _http.Send(HttpMethod.Get, path, null, cancellationToken);

    public async Task<JsonObject> Post(string step, string path, JsonObject? body, CancellationToken cancellationToken)
    {
        using var content = body is null ? null : LocalHttp.Json(body);
        return Require(step, await _http.Send(HttpMethod.Post, path, content, cancellationToken));
    }

    // Error bodies of the API carry no secrets.
    public static JsonObject Require(string step, JsonReply reply)
    {
        if (reply.IsSuccess)
            return reply.Body;

        var hint =
            reply.Status == HttpStatusCode.TooManyRequests && reply.RetryAfter is { } wait
                ? $" Try again in {wait.TotalSeconds:0} s."
                : string.Empty;
        throw new ScriptFailure($"{step} failed with {(int)reply.Status}.{hint} {reply.Body.ToJsonString()}");
    }

    public void Dispose() => _http.Dispose();
}
