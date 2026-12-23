using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace GameOver.Web.Host.ErrorHandling;

// The only place that logs an unhandled exception. ExceptionHandlerMiddleware skips its own error record when an
// IExceptionHandler returns true (default of ExceptionHandlerOptions.SuppressDiagnosticsCallback).
internal sealed class UnhandledExceptionHandler : IExceptionHandler
{
    private const string TraceIdExtension = "traceId";

    private readonly ILogger<UnhandledExceptionHandler> _logger;
    private readonly IProblemDetailsService _problemDetails;

    public UnhandledExceptionHandler(ILogger<UnhandledExceptionHandler> logger, IProblemDetailsService problemDetails)
    {
        _logger = logger;
        _problemDetails = problemDetails;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        _logger.LogError(
            exception,
            "Unhandled exception in {Method} {Route}, trace {TraceId}",
            httpContext.Request.Method,
            RouteOf(httpContext),
            traceId
        );
        await WriteProblem(httpContext, traceId);
        return true;
    }

    // The middleware clears the endpoint from HttpContext before calling handlers; the feature keeps it. The route
    // pattern, unlike the raw path and query string, cannot carry personal data.
    private static string? RouteOf(HttpContext httpContext) =>
        (httpContext.Features.Get<IExceptionHandlerFeature>()?.Endpoint as RouteEndpoint)?.RoutePattern.RawText;

    // An Accept header without JSON makes the writer decline; the response stays an empty 500.
    private async Task WriteProblem(HttpContext httpContext, string traceId)
    {
        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await _problemDetails.TryWriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Extensions = { [TraceIdExtension] = traceId },
                },
            }
        );
    }
}
