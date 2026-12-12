using System.Text.Json.Serialization.Metadata;

namespace GameOver.BuildingBlocks.Infrastructure.Http;

public closed record ApiContent
{
    public static ApiContent EmptyJsonObject { get; } = new EmptyJsonObjectApiContent();

    public static ApiContent Json<T>(T value, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(typeInfo);
        return new JsonApiContent(value, typeInfo);
    }

    public static ApiContent Form(IReadOnlyList<KeyValuePair<string, string>> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return new FormApiContent(fields);
    }
}

internal sealed record JsonApiContent(object Value, JsonTypeInfo TypeInfo) : ApiContent;

internal sealed record FormApiContent(IReadOnlyList<KeyValuePair<string, string>> Fields) : ApiContent;

internal sealed record EmptyJsonObjectApiContent : ApiContent;
