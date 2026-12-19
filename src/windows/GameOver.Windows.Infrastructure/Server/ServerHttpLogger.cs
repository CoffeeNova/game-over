using Microsoft.Extensions.Http.Logging;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Infrastructure.Server;

// Logs host and operation only, never the path, query, headers, or body.
internal sealed class ServerHttpLogger : IHttpClientLogger
{
    private readonly ILogger<ServerHttpLogger> _logger;

    public ServerHttpLogger(ILogger<ServerHttpLogger> logger)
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
        request.Options.TryGetValue(ServerHttpClient.Operation, out var operation) ? operation : null;
}
