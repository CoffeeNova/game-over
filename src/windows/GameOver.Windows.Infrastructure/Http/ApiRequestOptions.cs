namespace GameOver.Windows.Infrastructure.Http;

internal static class ApiRequestOptions
{
    public static readonly HttpRequestOptionsKey<string> Operation = new("operation");
}
