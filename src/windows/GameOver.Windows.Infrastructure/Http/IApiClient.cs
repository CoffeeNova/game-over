namespace GameOver.Windows.Infrastructure.Http;

internal interface IApiClient
{
    Task<ApiResponse> Send(ApiRequest request, CancellationToken cancellationToken);
}

internal sealed record ApiReplied(int StatusCode)
{
    public bool IsSuccess => StatusCode is >= 200 and <= 299;
}

internal enum ApiUnavailableReason
{
    ConnectionFailed,
    Timeout,
}

internal sealed record ApiUnavailable(ApiUnavailableReason Reason);

internal union ApiResponse(ApiReplied, ApiUnavailable);
