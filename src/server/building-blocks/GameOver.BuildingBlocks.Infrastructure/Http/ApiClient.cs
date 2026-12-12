using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace GameOver.BuildingBlocks.Infrastructure.Http;

internal sealed class ApiClient : IApiClient
{
    private const string AcceptedStatusesWithBody = "Accepted statuses are not supported when a body is read.";

    private readonly IHttpClientFactory _clients;
    private readonly string _name;

    internal ApiClient(IHttpClientFactory clients, string name)
    {
        _clients = clients;
        _name = name;
    }

    public async Task<HttpStatusCode> Send(ApiRequest request, CancellationToken cancellationToken)
    {
        using var response = await Execute(request, cancellationToken);
        if (response.IsSuccessStatusCode || request.AcceptedStatuses.Contains(response.StatusCode))
            return response.StatusCode;
        throw Failure(request, response.StatusCode, "unexpected status code");
    }

    public async Task<TResponse> Send<TResponse>(
        ApiRequest request,
        JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken
    )
    {
        if (request.AcceptedStatuses.Count > 0)
            throw new ArgumentException(AcceptedStatusesWithBody, nameof(request));
        using var response = await Execute(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw Failure(request, response.StatusCode, "unexpected status code");
        return await ReadBody(request, response, responseType, cancellationToken);
    }

    private async Task<HttpResponseMessage> Execute(ApiRequest request, CancellationToken cancellationToken)
    {
        if (!request.Uri.IsAbsoluteUri)
            throw new ArgumentException("The request URI must be absolute.", nameof(request));
        using var message = CreateMessage(request);
        return await SendMessage(request, message, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendMessage(
        ApiRequest request,
        HttpRequestMessage message,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await _clients.CreateClient(_name).SendAsync(message, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw Failure(request, null, "network failure", exception);
        }
        catch (TimeoutRejectedException exception)
        {
            throw Failure(request, null, "request timed out", exception);
        }
        catch (BrokenCircuitException exception)
        {
            throw Failure(request, null, "circuit breaker is open", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw Failure(request, null, "request timed out", exception);
        }
    }

    private async Task<TResponse> ReadBody<TResponse>(
        ApiRequest request,
        HttpResponseMessage response,
        JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken
    )
    {
        // HttpRequestException is not caught here: the body is already buffered inside SendAsync (ResponseContentRead),
        // so mid-body network errors are mapped in SendMessage.
        try
        {
            var body = await response.Content.ReadFromJsonAsync(responseType, cancellationToken);
            return body ?? throw Failure(request, response.StatusCode, "response body is empty");
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            throw Failure(request, response.StatusCode, "response body is not valid JSON", exception);
        }
    }

    private static HttpRequestMessage CreateMessage(ApiRequest request)
    {
        var message = new HttpRequestMessage(request.Method, request.Uri);
        message.Options.Set(ApiRequestOptions.Operation, request.Operation);
        message.Options.Set(ApiRequestOptions.Retryable, request.Retryable);
        if (request.BearerToken is not null)
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.BearerToken);
        if (request.Content is not null)
            message.Content = CreateContent(request.Content);
        return message;
    }

    private static HttpContent CreateContent(ApiContent content) =>
        content switch
        {
            JsonApiContent json => JsonContent.Create(json.Value, json.TypeInfo),
            FormApiContent form => new FormUrlEncodedContent(form.Fields),
            EmptyJsonObjectApiContent => new StringContent("{}", Encoding.UTF8, "application/json"),
            null => throw new UnreachableException(),
        };

    private ExternalApiException Failure(
        ApiRequest request,
        HttpStatusCode? statusCode,
        string reason,
        Exception? innerException = null
    ) => new(_name, request.Method, request.Operation, statusCode, reason, innerException);
}
