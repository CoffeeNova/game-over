using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.Retry;

namespace GameOver.BuildingBlocks.Infrastructure.Http;

internal static class ApiRetryPolicy
{
    private static readonly HashSet<HttpMethod> _repeatableMethods =
    [
        HttpMethod.Get,
        HttpMethod.Head,
        HttpMethod.Options,
        HttpMethod.Put,
        HttpMethod.Delete,
    ];

    public static ValueTask<bool> ShouldRetry(RetryPredicateArguments<HttpResponseMessage> arguments)
    {
        if (!HttpClientResiliencePredicates.IsTransient(arguments.Outcome))
            return ValueTask.FromResult(false);
        var request = arguments.Context.GetRequestMessage();
        return ValueTask.FromResult(request is not null && IsRepeatable(request));
    }

    private static bool IsRepeatable(HttpRequestMessage request) =>
        _repeatableMethods.Contains(request.Method)
        || (request.Options.TryGetValue(ApiRequestOptions.Retryable, out var retryable) && retryable);
}
