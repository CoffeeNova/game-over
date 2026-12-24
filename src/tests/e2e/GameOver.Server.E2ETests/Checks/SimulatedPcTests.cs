using System.Net;
using System.Text;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Devices;

namespace GameOver.Server.E2ETests.Checks;

public sealed class SimulatedPcTests
{
    private const string Started = """
        {"pairingId":"0193e0a0-0000-7000-8000-000000000001","userCode":"BCDF-GHJK","expiresAt":"2026-01-01T00:10:00Z","interval":5}
        """;

    [Test]
    public async Task Start_NamesOverlay_WhenApiLimitsStart()
    {
        // Arrange
        using var http = new HttpClient(new StartHandler(HttpStatusCode.TooManyRequests));
        using var pc = new SimulatedPc(Api(http), http);

        // Act and Assert
        var error = await Should.ThrowAsync<InvalidOperationException>(() => pc.Start(CancellationToken.None));
        error.Message.ShouldContain("docker-compose.e2e.yml");
    }

    [Test]
    public async Task Start_SendsOwnAddress_WhenPcsDiffer()
    {
        // Arrange
        var handler = new StartHandler(HttpStatusCode.Created);
        using var http = new HttpClient(handler);
        using var first = new SimulatedPc(Api(http), http);
        using var second = new SimulatedPc(Api(http), http);

        // Act
        await first.Start(CancellationToken.None);
        await second.Start(CancellationToken.None);

        // Assert
        handler.Addresses.Count.ShouldBe(2);
        handler.Addresses.ShouldBeUnique();
        handler.Addresses.ShouldAllBe(address =>
            address.StartsWith("198.18.", StringComparison.Ordinal)
            || address.StartsWith("198.19.", StringComparison.Ordinal)
        );
    }

    [Test]
    public async Task RequestToken_ReturnsStatus_WhenAnswerIsNotJson()
    {
        // Arrange
        using var http = new HttpClient(new GatewayErrorHandler());
        using var pc = new SimulatedPc(Api(http), http);
        var identity = new PairingIdentityResponse(
            Guid.NewGuid(),
            "subject",
            "key",
            new Uri("http://localhost:8080/oauth/v2/token"),
            "http://localhost:8080",
            ["openid"]
        );

        // Act
        var reply = await pc.RequestToken(identity, pc.Key, CancellationToken.None);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.BadGateway);
        reply.FieldNames.ShouldBeEmpty();
        reply.AccessToken.ShouldBeNull();
    }

    private static ApiClient Api(HttpClient http) => new(http, new Uri("http://localhost:5081"));

    private sealed class GatewayErrorHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("Bad Gateway") }
            );
    }

    private sealed class StartHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;

        public StartHandler(HttpStatusCode status)
        {
            _status = status;
        }

        public List<string> Addresses { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Addresses.AddRange(request.Headers.GetValues("X-Forwarded-For"));
            return Task.FromResult(
                new HttpResponseMessage(_status)
                {
                    Content = new StringContent(Started, Encoding.UTF8, "application/json"),
                }
            );
        }
    }
}
