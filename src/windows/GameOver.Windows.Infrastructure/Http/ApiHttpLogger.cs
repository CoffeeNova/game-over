using Microsoft.Extensions.Http.Logging;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Infrastructure.Http;

// What may be logged: ADR-0029, decision 4.
internal sealed class ApiHttpLogger : IHttpClientLogger
{
    private readonly ILogger<ApiHttpLogger> _logger;

    public ApiHttpLogger(ILogger<ApiHttpLogger> logger)
    {
        _logger = logger;
    }

    public object? LogRequestStart(HttpRequestMessage request) => null;

    public void LogRequestStop(
        object? context,
        HttpRequestMessage request,
        HttpResponseMessage response,
        TimeSpan elapsed
    ) =>
        _logger.LogDebug(
            "{Method} {Host} {Operation} returned {StatusCode} in {ElapsedMilliseconds} ms.",
            request.Method.Method,
            request.RequestUri?.Host,
            OperationOf(request),
            (int)response.StatusCode,
            elapsed.TotalMilliseconds
        );

    public void LogRequestFailed(
        object? context,
        HttpRequestMessage request,
        HttpResponseMessage? response,
        Exception exception,
        TimeSpan elapsed
    ) =>
        _logger.LogDebug(
            "{Method} {Host} {Operation} failed with {ExceptionType} after {ElapsedMilliseconds} ms.",
            request.Method.Method,
            request.RequestUri?.Host,
            OperationOf(request),
            exception.GetType().Name,
            elapsed.TotalMilliseconds
        );

    private static string? OperationOf(HttpRequestMessage request) =>
        request.Options.TryGetValue(ApiRequestOptions.Operation, out var operation) ? operation : null;
}
