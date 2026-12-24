using System.Net;

namespace GameOver.Server.E2ETests.Devices;

internal sealed record ProviderReply(HttpStatusCode Status, IReadOnlyList<string> FieldNames, string? AccessToken)
{
    public override string ToString() => $"HTTP {(int)Status}";
}
