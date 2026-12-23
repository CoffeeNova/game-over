using System.Collections.Concurrent;
using System.Net.WebSockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace GameOver.Web.Host.IntegrationTests.Forwarding;

// The API as the panel host sees it, on Kestrel. Records every request and echoes messages at /hubs/echo.
internal sealed class StubApi : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ConcurrentQueue<ReceivedRequest> _requests = new();

    private StubApi(WebApplication app)
    {
        _app = app;
        Address = string.Empty;
    }

    public string Address { get; private set; }

    public IReadOnlyList<ReceivedRequest> Requests => [.. _requests];

    // Answers 200 without a body when not set.
    public Func<HttpContext, Task>? Respond { get; set; }

    public static async Task<StubApi> Start()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var api = new StubApi(builder.Build());
        api._app.UseWebSockets();
        api._app.Run(api.Answer);
        await api._app.StartAsync();
        api.Address = api._app.Urls.Single();
        return api;
    }

    // Closes the port, so connections are refused.
    public Task Stop() => _app.StopAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private async Task Answer(HttpContext context)
    {
        using var reader = new StreamReader(context.Request.Body);
        var body = context.WebSockets.IsWebSocketRequest ? string.Empty : await reader.ReadToEndAsync();
        _requests.Enqueue(
            new ReceivedRequest(
                context.Request.Method,
                $"{context.Request.Path.ToUriComponent()}{context.Request.QueryString}",
                context.Request.Headers.ToDictionary(StringComparer.OrdinalIgnoreCase),
                body
            )
        );
        if (context.WebSockets.IsWebSocketRequest && context.Request.Path == "/hubs/echo")
            await Echo(context);
        else if (Respond is not null)
            await Respond(context);
    }

    private static async Task Echo(HttpContext context)
    {
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var buffer = new byte[1024];
        var received = await socket.ReceiveAsync(buffer, context.RequestAborted);
        await socket.SendAsync(
            buffer.AsMemory(0, received.Count),
            received.MessageType,
            received.EndOfMessage,
            context.RequestAborted
        );
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, context.RequestAborted);
    }
}
