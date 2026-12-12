using System.Net;

namespace GameOver.BuildingBlocks.UnitTests.Http;

internal sealed class StubHandler : HttpMessageHandler
{
    private readonly Queue<Func<CancellationToken, Task<HttpResponseMessage>>> _responses = [];
    private readonly List<RecordedRequest> _requests = [];

    public IReadOnlyList<RecordedRequest> Requests => _requests;

    public StubHandler Respond(HttpStatusCode statusCode, string body = "")
    {
        _responses.Enqueue(_ =>
            Task.FromResult(new HttpResponseMessage(statusCode) { Content = new StringContent(body) })
        );
        return this;
    }

    public StubHandler Throw(Func<Exception> exception)
    {
        _responses.Enqueue(_ => throw exception());
        return this;
    }

    public StubHandler Run(Func<CancellationToken, Task<HttpResponseMessage>> behavior)
    {
        _responses.Enqueue(behavior);
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        _requests.Add(await Record(request, cancellationToken));
        var next = _responses.Count > 1 ? _responses.Dequeue() : _responses.Peek();
        return await next(cancellationToken);
    }

    private static async Task<RecordedRequest> Record(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return new RecordedRequest(
            request.Method,
            request.RequestUri,
            request.Headers.Authorization?.ToString(),
            request.Content?.Headers.ContentType?.ToString(),
            body
        );
    }
}

internal sealed record RecordedRequest(
    HttpMethod Method,
    Uri? Uri,
    string? Authorization,
    string? ContentType,
    string? Body
);
