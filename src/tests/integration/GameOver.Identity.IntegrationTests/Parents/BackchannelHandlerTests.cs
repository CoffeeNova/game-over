using System.Net;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Infrastructure.IdentityProvider;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.IntegrationTests.Parents;

public sealed class BackchannelHandlerTests
{
    [Test]
    public async Task SendAsync_SendsToBackchannelWithIssuerHost_WhenRequestTargetsAuthority()
    {
        // Arrange
        var (invoker, inner) = CreateInvoker(new Uri("http://identity-proxy:8080"));

        // Act
        await Send(invoker, "http://localhost:8080/.well-known/openid-configuration?x=1");

        // Assert
        inner.RequestUri.ShouldBe(new Uri("http://identity-proxy:8080/.well-known/openid-configuration?x=1"));
        inner.Host.ShouldBe("localhost:8080");
    }

    [Test]
    public async Task SendAsync_KeepsRequest_WhenBackchannelIsNotSet()
    {
        // Arrange
        var (invoker, inner) = CreateInvoker(null);

        // Act
        await Send(invoker, "http://localhost:8080/oauth/v2/keys");

        // Assert
        inner.RequestUri.ShouldBe(new Uri("http://localhost:8080/oauth/v2/keys"));
        inner.Host.ShouldBeNull();
    }

    [TestCase("http://localhost:9090/oauth/v2/keys")]
    [TestCase("https://localhost:8080/oauth/v2/keys")]
    [TestCase("http://attacker.example:8080/oauth/v2/keys")]
    public async Task SendAsync_KeepsRequest_WhenRequestTargetsAnotherOrigin(string url)
    {
        // Arrange
        var (invoker, inner) = CreateInvoker(new Uri("http://identity-proxy:8080"));

        // Act
        await Send(invoker, url);

        // Assert
        inner.RequestUri.ShouldBe(new Uri(url));
        inner.Host.ShouldBeNull();
    }

    private static (HttpMessageInvoker Invoker, RecordingHandler Inner) CreateInvoker(Uri? backchannel)
    {
        var options = new IdentityProviderOptions
        {
            Authority = new Uri("http://localhost:8080"),
            Audience = "audience",
            ParentClientId = "client",
            BackchannelAddress = backchannel,
        };
        var inner = new RecordingHandler();
        var handler = new BackchannelHandler(Options.Create(options)) { InnerHandler = inner };
        return (new HttpMessageInvoker(handler), inner);
    }

    private static async Task Send(HttpMessageInvoker invoker, string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await invoker.SendAsync(request, CancellationToken.None);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        public string? Host { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            RequestUri = request.RequestUri;
            Host = request.Headers.Host;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
