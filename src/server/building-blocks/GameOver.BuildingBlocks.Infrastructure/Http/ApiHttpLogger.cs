using Microsoft.Extensions.Http.Logging;
using Microsoft.Extensions.Logging;

namespace GameOver.BuildingBlocks.Infrastructure.Http;

// Logs method, host, operation, status, and duration only. The URI path and query, headers, and bodies can carry
// identifiers and tokens, so they are never logged. Without an operation (framework consumers such as OIDC metadata
// retrieval) the path is logged, which is a fixed well-known path there.
internal sealed class ApiHttpLogger : IHttpClientLogger
{
    private readonly ILogger<ApiHttpLogger> _logger;

    private const int FirstErrorStatus = 400;

    public ApiHttpLogger(ILogger<ApiHttpLogger> logger)
    {
        _logger = logger;
    }

    public object? LogRequestStart(HttpRequestMessage request)
    {
        _logger.LogDebug(
            "Outbound {Method} {Operation} to {Host} started.",
            request.Method.Method,
            Operation(request),
            request.RequestUri?.Host
        );
        return null;
    }

    public void LogRequestStop(
        object? context,
        HttpRequestMessage request,
        HttpResponseMessage response,
        TimeSpan elapsed
    )
    {
        if ((int)response.StatusCode < FirstErrorStatus)
            LogCompleted(request, response, elapsed);
        else
            LogRejected(request, response, elapsed);
    }

    public void LogRequestFailed(
        object? context,
        HttpRequestMessage request,
        HttpResponseMessage? response,
        Exception exception,
        TimeSpan elapsed
    )
    {
        _logger.LogWarning(
            exception,
            "Outbound {Method} {Operation} to {Host} failed after {ElapsedMilliseconds} ms.",
            request.Method.Method,
            Operation(request),
            request.RequestUri?.Host,
            elapsed.TotalMilliseconds
        );
    }

    private void LogCompleted(HttpRequestMessage request, HttpResponseMessage response, TimeSpan elapsed) =>
        _logger.LogInformation(
            "Outbound {Method} {Operation} to {Host} returned {StatusCode} in {ElapsedMilliseconds} ms.",
            request.Method.Method,
            Operation(request),
            request.RequestUri?.Host,
            (int)response.StatusCode,
            elapsed.TotalMilliseconds
        );

    private void LogRejected(HttpRequestMessage request, HttpResponseMessage response, TimeSpan elapsed) =>
        _logger.LogWarning(
            "Outbound {Method} {Operation} to {Host} returned {StatusCode} in {ElapsedMilliseconds} ms.",
            request.Method.Method,
            Operation(request),
            request.RequestUri?.Host,
            (int)response.StatusCode,
            elapsed.TotalMilliseconds
        );

    private static string? Operation(HttpRequestMessage request) =>
        request.Options.TryGetValue(ApiRequestOptions.Operation, out var operation)
            ? operation
            : request.RequestUri?.AbsolutePath;
}
