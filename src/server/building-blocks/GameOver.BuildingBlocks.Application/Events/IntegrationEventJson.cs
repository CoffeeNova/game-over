using System.Text.Json;

namespace GameOver.BuildingBlocks.Application.Events;

internal static class IntegrationEventJson
{
    // By default a missing or null property silently becomes an empty value, and an event with an empty ID would be
    // deleted as handled.
    public static readonly JsonSerializerOptions Options = new()
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };
}
