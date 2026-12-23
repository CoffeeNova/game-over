using System.Net;
using System.Net.WebSockets;
using System.Text;
using GameOver.Web.Host.IntegrationTests.Sessions;
using Microsoft.AspNetCore.Authentication;

namespace GameOver.Web.Host.IntegrationTests.Forwarding;

public sealed class HubForwardingTests
{
    private PanelTestHost _host;

    private const string EchoPath = "/hubs/echo";

    [SetUp]
    public async Task StartHost() => _host = await PanelTestHost.Start();

    [TearDown]
    public async Task StopHost() => await _host.DisposeAsync();

    [Test]
    public async Task ConnectHub_EchoesMessage_WhenOriginIsPanel()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        using var socket = browser.CreateSocket(PanelHostFactory.PanelOrigin);

        // Act
        await socket.ConnectAsync(browser.SocketAddress(EchoPath), CancellationToken.None);
        var echo = await SendAndReceive(socket, "hello");

        // Assert
        echo.ShouldBe("hello");
        var token = SessionTickets.Read(_host, browser).Properties.GetTokenValue("access_token");
        var received = _host.Api.Requests.ShouldHaveSingleItem();
        received.Header("Authorization").ShouldBe($"Bearer {token}");
        received.Headers.ShouldNotContainKey("Cookie");
    }

    [TestCase("https://evil.test")]
    [TestCase(null)]
    public async Task ConnectHub_ReturnsForbidden_WhenOriginIsNotPanel(string? origin)
    {
        // Arrange
        var browser = await _host.SignedInBrowser();

        // Act
        var status = await ConnectRefused(browser, origin);

        // Assert
        status.ShouldBe(HttpStatusCode.Forbidden);
        _host.Api.Requests.ShouldBeEmpty();
    }

    [Test]
    public async Task ConnectHub_ReturnsUnauthorized_WhenThereIsNoSession()
    {
        // Act
        var status = await ConnectRefused(_host.NewBrowser(), PanelHostFactory.PanelOrigin);

        // Assert
        status.ShouldBe(HttpStatusCode.Unauthorized);
        _host.Api.Requests.ShouldBeEmpty();
    }

    private static async Task<HttpStatusCode> ConnectRefused(PanelBrowser browser, string? origin)
    {
        using var socket = browser.CreateSocket(origin);
        await Should.ThrowAsync<WebSocketException>(
            socket.ConnectAsync(browser.SocketAddress(EchoPath), CancellationToken.None)
        );
        return socket.HttpStatusCode;
    }

    private static async Task<string> SendAndReceive(ClientWebSocket socket, string message)
    {
        await socket.SendAsync(
            Encoding.UTF8.GetBytes(message),
            WebSocketMessageType.Text,
            endOfMessage: true,
            CancellationToken.None
        );
        var buffer = new byte[1024];
        var received = await socket.ReceiveAsync(buffer, CancellationToken.None);
        return Encoding.UTF8.GetString(buffer, 0, received.Count);
    }
}
