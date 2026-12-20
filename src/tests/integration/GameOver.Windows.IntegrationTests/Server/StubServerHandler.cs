using System.Net;
using GameOver.Windows.Infrastructure.Http;

namespace GameOver.Windows.IntegrationTests.Server;

internal sealed class StubServerHandler : HttpMessageHandler
{
    private Func<CancellationToken, Task<HttpResponseMessage>> _behavior = _ =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));

    public List<Uri> Requests { get; } = [];

    public List<string?> Operations { get; } = [];

    public StubServerHandler RespondWith(HttpStatusCode statusCode)
    {
        _behavior = _ => Task.FromResult(new HttpResponseMessage(statusCode));
        return this;
    }

    public StubServerHandler Throw(Exception exception)
    {
        _behavior = _ => Task.FromException<HttpResponseMessage>(exception);
        return this;
    }

    public StubServerHandler Hang()
    {
        _behavior = async cancellationToken =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        Requests.Add(request.RequestUri!);
        Operations.Add(request.Options.TryGetValue(ApiRequestOptions.Operation, out var operation) ? operation : null);
        return _behavior(cancellationToken);
    }
}
