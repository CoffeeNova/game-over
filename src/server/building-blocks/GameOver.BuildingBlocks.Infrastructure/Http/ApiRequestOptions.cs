namespace GameOver.BuildingBlocks.Infrastructure.Http;

internal static class ApiRequestOptions
{
    public static readonly HttpRequestOptionsKey<string> Operation = new("GameOver.Operation");

    public static readonly HttpRequestOptionsKey<bool> Retryable = new("GameOver.Retryable");
}
