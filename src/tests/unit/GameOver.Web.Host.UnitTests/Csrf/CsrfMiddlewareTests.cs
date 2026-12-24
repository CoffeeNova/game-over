using GameOver.Web.Host.Configuration;
using GameOver.Web.Host.Csrf;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.UnitTests.Csrf;

public sealed class CsrfMiddlewareTests
{
    private const string PanelOrigin = "https://panel.test";

    // Several values of one header are separated by '|'.
    private static readonly string?[] _foreignOrigins =
    [
        null,
        "null",
        "https://evil.test",
        "http://panel.test",
        "https://panel.test:444",
        "https://panel.test.evil.test",
        "https://PANEL.test",
        "https://panel.test|https://panel.test",
    ];

    private static readonly string?[] _wrongHeaders = [null, "0", "1|1", "1,1"];

    [Test]
    public async Task InvokeAsync_CallsNext_WhenHeaderIsRequiredAndSent()
    {
        // Act
        var result = await Invoke(CsrfCheck.Header, Request(header: "1"));

        // Assert
        AssertPassed(result);
    }

    [TestCaseSource(nameof(_wrongHeaders))]
    public async Task InvokeAsync_ReturnsForbidden_WhenHeaderIsRequiredAndWrong(string? header)
    {
        // Act
        var result = await Invoke(CsrfCheck.Header, Request(header, PanelOrigin));

        // Assert
        AssertForbidden(result);
    }

    [Test]
    public async Task InvokeAsync_CallsNext_WhenOriginIsRequiredAndIsThePanel()
    {
        // Act
        var result = await Invoke(CsrfCheck.Origin, Request(origin: PanelOrigin));

        // Assert
        AssertPassed(result);
    }

    [TestCaseSource(nameof(_foreignOrigins))]
    public async Task InvokeAsync_ReturnsForbidden_WhenOriginIsRequiredAndForeign(string? origin)
    {
        // Act
        var result = await Invoke(CsrfCheck.Origin, Request(header: "1", origin));

        // Assert
        AssertForbidden(result);
    }

    [Test]
    public async Task InvokeAsync_CallsNext_WhenPlainHubRequestHasHeader()
    {
        // Act
        var result = await Invoke(CsrfCheck.HeaderOrWebSocketOrigin, Request(header: "1"));

        // Assert
        AssertPassed(result);
    }

    [TestCaseSource(nameof(_wrongHeaders))]
    public async Task InvokeAsync_ReturnsForbidden_WhenPlainHubRequestHasWrongHeader(string? header)
    {
        // Act
        var result = await Invoke(CsrfCheck.HeaderOrWebSocketOrigin, Request(header, PanelOrigin));

        // Assert
        AssertForbidden(result);
    }

    [Test]
    public async Task InvokeAsync_CallsNext_WhenWebSocketOriginIsThePanel([Values] WebSocketStart start)
    {
        // Act
        var result = await Invoke(CsrfCheck.HeaderOrWebSocketOrigin, WebSocket(start, origin: PanelOrigin));

        // Assert
        AssertPassed(result);
    }

    [Test]
    public async Task InvokeAsync_ReturnsForbidden_WhenWebSocketOriginIsForeign(
        [Values] WebSocketStart start,
        [ValueSource(nameof(_foreignOrigins))] string? origin
    )
    {
        // Act
        var result = await Invoke(CsrfCheck.HeaderOrWebSocketOrigin, WebSocket(start, origin, header: "1"));

        // Assert
        AssertForbidden(result);
    }

    [Test]
    public async Task InvokeAsync_CallsNext_WhenNoCheckIsRequired()
    {
        // Act
        var result = await Invoke(CsrfCheck.None, Request());

        // Assert
        AssertPassed(result);
    }

    [Test]
    public async Task InvokeAsync_ReturnsForbidden_WhenEndpointDeclaresNothing()
    {
        // Act
        var result = await Invoke(check: null, Request(header: "1", origin: PanelOrigin));

        // Assert
        AssertForbidden(result);
    }

    [Test]
    public async Task InvokeAsync_CallsNext_WhenNoEndpointMatches()
    {
        // Arrange
        var context = Request();
        var nextRan = false;
        var middleware = Middleware(() => nextRan = true);

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        nextRan.ShouldBeTrue();
    }

    private static void AssertPassed(CsrfResult result)
    {
        result.NextRan.ShouldBeTrue();
        result.Status.ShouldBe(StatusCodes.Status200OK);
    }

    private static void AssertForbidden(CsrfResult result)
    {
        result.NextRan.ShouldBeFalse();
        result.Status.ShouldBe(StatusCodes.Status403Forbidden);
    }

    private static async Task<CsrfResult> Invoke(CsrfCheck? check, DefaultHttpContext context)
    {
        var nextRan = false;
        var metadata = check is { } value ? new EndpointMetadataCollection(new CsrfMetadata(value)) : null;
        context.SetEndpoint(new Endpoint(null, metadata, "test"));

        await Middleware(() => nextRan = true).InvokeAsync(context);
        return new CsrfResult(nextRan, context.Response.StatusCode);
    }

    private static CsrfMiddleware Middleware(Action next) =>
        new(
            _ =>
            {
                next();
                return Task.CompletedTask;
            },
            Options.Create(new PanelOptions { Origin = PanelOrigin }),
            Substitute.For<IProblemDetailsService>()
        );

    private static DefaultHttpContext Request(string? header = null, string? origin = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        if (header is not null)
            context.Request.Headers["X-CSRF"] = header.Split('|');

        if (origin is not null)
            context.Request.Headers.Origin = origin.Split('|');

        return context;
    }

    private static DefaultHttpContext WebSocket(WebSocketStart start, string? origin, string? header = null)
    {
        var context = Request(header, origin);
        if (start == WebSocketStart.Upgrade)
        {
            context.Request.Headers.Upgrade = "WebSocket";
            return context;
        }

        var connect = Substitute.For<IHttpExtendedConnectFeature>();
        connect.IsExtendedConnect.Returns(true);
        connect.Protocol.Returns("websocket");
        context.Request.Method = HttpMethods.Connect;
        context.Features.Set(connect);
        return context;
    }

    // HTTP/1.1 upgrades a GET request, HTTP/2 sends an extended CONNECT.
    public enum WebSocketStart
    {
        Upgrade,
        ExtendedConnect,
    }

    private sealed record CsrfResult(bool NextRan, int Status);
}
