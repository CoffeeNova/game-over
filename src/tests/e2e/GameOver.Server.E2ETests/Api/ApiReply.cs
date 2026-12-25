using System.Net;
using System.Text.Json;

namespace GameOver.Server.E2ETests.Api;

internal sealed record ApiReply(HttpStatusCode Status, string? Location, bool HasRetryAfter, string Content)
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
    };

    public string? ETag { get; init; }

    public JsonElement Json => JsonElement.Parse(Content);

    public IReadOnlyList<string> FieldNames => [.. Json.EnumerateObject().Select(property => property.Name)];

    public T Read<T>() =>
        JsonSerializer.Deserialize<T>(Content, _options)
        ?? throw new InvalidOperationException($"The API answered null instead of {typeof(T).Name}.");

    public ApiReply Require(HttpStatusCode expected, string step) =>
        Status == expected
            ? this
            : throw new InvalidOperationException($"{step} gave HTTP {(int)Status} instead of {(int)expected}.");

    // The content can hold a pairing code or an email.
    public override string ToString() => $"HTTP {(int)Status}";
}
