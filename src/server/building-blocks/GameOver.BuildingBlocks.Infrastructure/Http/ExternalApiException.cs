using System.Net;

namespace GameOver.BuildingBlocks.Infrastructure.Http;

// The message is built only from the client name, method, operation, status code, and a fixed reason, never from
// request or response data, so it is safe to log.
public sealed class ExternalApiException : Exception
{
    public ExternalApiException(
        string client,
        HttpMethod method,
        string operation,
        HttpStatusCode? statusCode,
        string reason,
        Exception? innerException = null
    )
        : base(BuildMessage(client, method, operation, statusCode, reason), innerException)
    {
        Client = client;
        Method = method;
        Operation = operation;
        StatusCode = statusCode;
    }

    public string Client { get; }

    public HttpMethod Method { get; }

    public string Operation { get; }

    public HttpStatusCode? StatusCode { get; }

    private static string BuildMessage(
        string client,
        HttpMethod method,
        string operation,
        HttpStatusCode? statusCode,
        string reason
    )
    {
        var status = statusCode is null ? string.Empty : $" with status {(int)statusCode}";
        return $"External API call {operation} ({method} via client {client}) failed{status}: {reason}.";
    }
}
