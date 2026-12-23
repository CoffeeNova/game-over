using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

internal sealed record JsonReply(HttpStatusCode Status, JsonObject Body, TimeSpan? RetryAfter, Uri? Location)
{
    public bool IsSuccess => (int)Status is >= 200 and < 300;

    // For Zitadel: its bodies can carry tokens and codes, so a failure names the step and the status only.
    public JsonObject Require(string step) =>
        IsSuccess ? Body : throw new ScriptFailure($"{step} failed with {(int)Status}.");
}

internal static class LocalHttp
{
    // Tokens go to local services only: no proxy, no redirect to another address.
    public static HttpClient Create(string baseAddress, string? token = null)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
        };
        var http = new HttpClient(handler) { BaseAddress = new Uri(baseAddress) };
        if (token is not null)
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    public static StringContent Json(JsonObject body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

    extension(HttpClient http)
    {
        public async Task<JsonReply> Send(
            HttpMethod method,
            string path,
            HttpContent? content,
            CancellationToken cancellationToken
        )
        {
            using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
            request.Content = content;
            using var response = await http.SendAsync(request, cancellationToken);
            var body = await ReadBody(response.Content, cancellationToken);
            var headers = response.Headers;
            return new JsonReply(response.StatusCode, body, headers.RetryAfter?.Delta, headers.Location);
        }
    }

    extension(JsonNode node)
    {
        // Generated JSON writes a number as a number or as a string.
        public int Integer() => int.Parse(node.ToString(), CultureInfo.InvariantCulture);
    }

    extension(JsonObject body)
    {
        public string Text(string property) =>
            body[property]?.GetValue<string>() ?? throw new ScriptFailure($"The response has no {property}.");
    }

    private static async Task<JsonObject> ReadBody(HttpContent content, CancellationToken cancellationToken)
    {
        var mediaType = content.Headers.ContentType?.MediaType;
        if (mediaType is null || !mediaType.EndsWith("json", StringComparison.Ordinal))
            return [];

        var text = await content.ReadAsStringAsync(cancellationToken);
        return text.Length > 0 && JsonNode.Parse(text) is JsonObject body ? body : [];
    }
}
