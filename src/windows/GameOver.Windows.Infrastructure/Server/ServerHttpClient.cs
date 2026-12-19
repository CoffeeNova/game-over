namespace GameOver.Windows.Infrastructure.Server;

internal static class ServerHttpClient
{
    public const string Name = "server";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public static readonly HttpRequestOptionsKey<string> Operation = new("operation");
}
