using Microsoft.Extensions.Primitives;

namespace GameOver.Web.Host.IntegrationTests.Forwarding;

internal sealed record ReceivedRequest(
    string Method,
    string PathAndQuery,
    IReadOnlyDictionary<string, StringValues> Headers,
    string Body
)
{
    public string Header(string name) => Headers.TryGetValue(name, out var value) ? value.ToString() : string.Empty;
}
