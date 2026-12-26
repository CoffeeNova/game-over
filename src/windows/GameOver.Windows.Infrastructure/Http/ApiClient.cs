namespace GameOver.Windows.Infrastructure.Http;

internal sealed class ApiClient : IApiClient
{
    private const string RelativePathRequired = "A client with a base address takes only a relative path.";
    private const string AbsoluteUriRequired = "A client without a base address takes only an absolute URI.";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _name;

    public ApiClient(IHttpClientFactory httpClientFactory, string name)
    {
        _httpClientFactory = httpClientFactory;
        _name = name;
    }

    public async Task<ApiResponse> Send(ApiRequest request, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(_name);
        EnsureTarget(request, client);
        using var message = CreateMessage(request);
        try
        {
            using var response = await client.SendAsync(message, cancellationToken);
            return new ApiReplied((int)response.StatusCode);
        }
        catch (HttpRequestException)
        {
            return new ApiUnavailable(ApiUnavailableReason.ConnectionFailed);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ApiUnavailable(ApiUnavailableReason.Timeout);
        }
    }

    private static void EnsureTarget(ApiRequest request, HttpClient client)
    {
        if (client.BaseAddress is null)
        {
            if (!request.Uri.IsAbsoluteUri)
                throw new ArgumentException(AbsoluteUriRequired, nameof(request));
            return;
        }
        if (request.Uri.IsAbsoluteUri || request.Uri.OriginalString.StartsWith('/'))
            throw new ArgumentException(RelativePathRequired, nameof(request));
    }

    private static HttpRequestMessage CreateMessage(ApiRequest request)
    {
        var message = new HttpRequestMessage(request.Method, request.Uri);
        message.Options.Set(ApiRequestOptions.Operation, request.Operation);
        return message;
    }
}
