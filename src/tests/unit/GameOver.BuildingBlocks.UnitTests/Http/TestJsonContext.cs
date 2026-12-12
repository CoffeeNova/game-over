using System.Text.Json.Serialization;

namespace GameOver.BuildingBlocks.UnitTests.Http;

internal sealed record TestPayload(string Name);

[JsonSerializable(typeof(TestPayload))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class TestJsonContext : JsonSerializerContext;
