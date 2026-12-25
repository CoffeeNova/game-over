using System.Diagnostics;
using GameOver.Web.Host.Configuration;
using GameOver.Web.Host.ErrorHandling;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Forwarder;

namespace GameOver.Web.Host.Forwarding;

internal sealed class ApiForwarder : IApiForwarder, IDisposable
{
    private static readonly TimeSpan _connectTimeout = TimeSpan.FromSeconds(10);

    private readonly IHttpForwarder _forwarder;
    private readonly IProblemDetailsService _problemDetails;
    private readonly string _apiAddress;
    private readonly HttpTransformer _transformer;

    // One client for all parents, so it must not keep cookies.
    private readonly HttpMessageInvoker _client = new(
        new SocketsHttpHandler
        {
            UseCookies = false,
            UseProxy = false,
            AllowAutoRedirect = false,
            EnableMultipleHttp2Connections = true,
            ActivityHeadersPropagator = new ReverseProxyPropagator(DistributedContextPropagator.Current),
            ConnectTimeout = _connectTimeout,
        }
    );

    public ApiForwarder(
        IHttpForwarder forwarder,
        HttpTransformer transformer,
        IOptions<ApiOptions> options,
        IProblemDetailsService problemDetails
    )
    {
        _forwarder = forwarder;
        _transformer = transformer;
        _apiAddress = options.Value.BaseAddress;
        _problemDetails = problemDetails;
    }

    public async Task Forward(HttpContext context)
    {
        var error = await _forwarder.SendAsync(
            context,
            _apiAddress,
            _client,
            ForwarderRequestConfig.Empty,
            _transformer
        );

        // The forwarder sets only the status, for example 502 when the API is unreachable.
        var canAnswer = !context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested;
        if (error != ForwarderError.None && canAnswer)
            await _problemDetails.WriteStatus(context, context.Response.StatusCode);
    }

    public void Dispose() => _client.Dispose();
}
