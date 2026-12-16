using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

namespace GameOver.Host.IntegrationTests.RateLimiting;

[TestFixture]
public sealed class TrustedProxyTests
{
    private const string ForwardedFor = "X-Forwarded-For";

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task GetLimited_CountsOwnAddress_WhenNoNetworkIsTrusted()
    {
        // Arrange
        await using var host = new RateLimitTestHost();
        for (var i = 1; i <= 3; i++)
        {
            using var accepted = await Send(host, "127.0.0.1", [$"198.51.100.{i}"]);
            accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // Act
        using var response = await Send(host, "127.0.0.1", ["203.0.113.1"]);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Test]
    public async Task GetLimited_CountsOwnAddress_WhenLoopbackIsNotTrusted()
    {
        // Arrange
        await using var host = new RateLimitTestHost(Trust("10.0.0.0/8"));
        await FillQuota(host, "127.0.0.1", ["198.51.100.1"]);

        // Act
        using var response = await Send(host, "127.0.0.1", ["203.0.113.1"]);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Test]
    public async Task GetLimited_UsesRightMostForwardedAddress_WhenProxyIsTrusted()
    {
        // Arrange
        await using var host = new RateLimitTestHost(Trust("10.0.0.0/8"));
        await FillQuota(host, "10.0.0.5", ["198.51.100.1, 203.0.113.9"]);

        // Act
        using var response = await Send(host, "10.0.0.5", ["198.51.100.1, 203.0.113.10"]);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task GetLimited_UsesRightMostForwardedAddress_WhenSeveralHeadersArrive()
    {
        // Arrange
        await using var host = new RateLimitTestHost(Trust("10.0.0.0/8"));
        await FillQuota(host, "10.0.0.5", ["198.51.100.1", "203.0.113.9"]);

        // Act
        using var response = await Send(host, "10.0.0.5", ["198.51.100.1", "203.0.113.10"]);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task GetLimited_ParsesIpv6ForwardedAddressWithPort_WhenProxyIsTrusted()
    {
        // Arrange
        await using var host = new RateLimitTestHost(Trust("10.0.0.0/8"));
        await FillQuota(host, "10.0.0.5", ["[2001:db8::1]:443"]);

        // Act
        using var response = await Send(host, "10.0.0.5", ["[2001:db8:0:1::1]:443"]);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [TestCase("0.0.0.0/0")]
    [TestCase("::/0")]
    public async Task UseTrustedProxies_LogsWarning_WhenAllNetworksAreTrusted(string network)
    {
        // Arrange
        await using var host = new RateLimitTestHost(TrustWithProviderDebug(network));

        // Act
        var records = host.Factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();

        // Assert
        records.ShouldContain(record =>
            record.Level == LogLevel.Warning && record.Message.Contains("trust", StringComparison.OrdinalIgnoreCase)
        );
    }

    [TestCase("198.51.100.77", "203.0.113.4", "198.51.100.77")]
    [TestCase("10.0.0.5", "203.0.113.88-invalid", "203.0.113.88-invalid")]
    public async Task GetLimited_LogsNoAddress_WhenProviderEnablesDebug(
        string remote,
        string forwarded,
        string sensitive
    )
    {
        // Arrange
        await using var host = new RateLimitTestHost(TrustWithProviderDebug("10.0.0.0/8"));

        // Act
        using var response = await Send(host, remote, [forwarded]);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var records = host.Factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();
        records
            .SelectMany(LogCapture.Texts)
            .ShouldNotContain(text => text.Contains(sensitive, StringComparison.Ordinal));
    }

    [Test]
    public async Task UseTrustedProxies_Throws_WhenTrustedNetworkIsInvalid()
    {
        // Arrange
        var settings = Trust("10.0.0.0/33");

        // Act and Assert
        await Should.ThrowAsync<OptionsValidationException>(async () =>
        {
            await using var host = new RateLimitTestHost(settings);
        });
    }

    private static Dictionary<string, string?> Trust(string network) => new() { ["Proxy:TrustedNetworks:0"] = network };

    private static Dictionary<string, string?> TrustWithProviderDebug(string network)
    {
        var settings = Trust(network);
        settings[
            "Logging:Microsoft.Extensions.Logging.Testing.FakeLoggerProvider:LogLevel:Microsoft.AspNetCore.HttpOverrides.ForwardedHeadersMiddleware"
        ] = "Debug";
        return settings;
    }

    private static async Task FillQuota(RateLimitTestHost host, string remote, string[] forwarded)
    {
        for (var i = 0; i < 3; i++)
        {
            using var response = await Send(host, remote, forwarded);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    private static async Task<HttpResponseMessage> Send(RateLimitTestHost host, string remote, string[] forwarded)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, RateLimitTestHost.Path);
        request.Headers.Add(RateLimitTestHost.RemoteAddressHeader, remote);
        request.Headers.TryAddWithoutValidation(ForwardedFor, forwarded);
        return await host.Client.SendAsync(request, CancellationToken);
    }
}
