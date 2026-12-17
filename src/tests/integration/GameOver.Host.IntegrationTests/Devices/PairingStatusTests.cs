using System.Net;
using System.Text.Json.Nodes;
using System.Threading.RateLimiting;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.RateLimiting;
using GameOver.Identity.Contracts.Devices;
using GameOver.Shared.Contracts.Devices;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class PairingStatusTests
{
    private PairingTestHost _host = null!;
    private PartitionedRateLimiter<HttpContext> _existingLimiter = null!;
    private const string DefaultNetwork = "192.0.2.40";
    private const string Health = "/health/live";
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _existingLimiter = PartitionedRateLimiter.Create<HttpContext, bool>(HealthPartition);
        _host = await PairingTestHost.Create(configure: ConfigureExistingLimiter);
        _host.Issuer.EmailVerified = true;
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        await _host.DisposeAsync();
        await _existingLimiter.DisposeAsync();
    }

    [Test]
    public async Task GetPairingRequest_ReturnsPending_WhenNotConfirmed()
    {
        // Arrange
        var expiry = _host.Clock.GetUtcNow().AddMinutes(10);
        var pairingId = await Start();

        // Act
        var body = await PollForStatus(pairingId, "pending");

        // Assert
        body["expiresAt"]!.GetValue<DateTimeOffset>().ShouldBe(expiry);
        body["interval"]!.GetValue<int>().ShouldBe(5);
        body.ContainsKey("identity").ShouldBeFalse();
    }

    [Test]
    public async Task GetPairingRequest_ReturnsExpired_WhenClockPassesExpiry()
    {
        // Arrange
        var pairingId = await Start();
        _host.Clock.Advance(TimeSpan.FromMinutes(10));

        // Act / Assert
        await AssertExpired(pairingId);
    }

    [Test]
    public async Task GetPairingRequest_ReturnsExpired_WhenProvisioningDeadlinePasses()
    {
        // Arrange
        var pairingId = await Start();
        await ConfirmedPairings.Claim(_host, pairingId, Guid.NewGuid());
        _host.Clock.Advance(TimeSpan.FromSeconds(60));

        // Act / Assert
        await AssertExpired(pairingId);
    }

    [Test]
    public async Task GetPairingRequest_ReturnsPending_WhenClaimOutlivesOriginalExpiry()
    {
        // Arrange
        var pairingId = await Start();
        _host.Clock.Advance(TimeSpan.FromMinutes(9) + TimeSpan.FromSeconds(59));
        var claimTime = _host.Clock.GetUtcNow();
        await ConfirmedPairings.Claim(_host, pairingId, Guid.NewGuid());
        _host.Clock.Advance(TimeSpan.FromSeconds(2));

        // Act
        var body = await PollForStatus(pairingId, "pending");

        // Assert
        body["expiresAt"]!.GetValue<DateTimeOffset>().ShouldBe(claimTime.AddSeconds(60));
    }

    [Test]
    public async Task GetPairingRequest_ReturnsPaired_WhenConfirmed()
    {
        // Arrange
        var pairingId = await Start();
        var deviceId = await ConfirmedPairings.Confirm(_host, pairingId);
        var expected = await ConfirmedPairings.Find(_host, deviceId);

        // Act
        var rawBody = await PollBody(pairingId);

        // Assert
        rawBody.ShouldNotContain("BEGIN PUBLIC KEY");
        rawBody.ShouldNotContain("PRIVATE");
        var body = ParseStatus(rawBody, "paired");
        AssertIdentity(body["identity"].ShouldBeOfType<JsonObject>(), expected);
        AssertNoPendingFields(body);
    }

    [Test]
    public async Task GetPairingRequest_ReturnsExpired_WhenIdentityIsDeactivated()
    {
        // Arrange
        var pairingId = await Start();
        var deviceId = await ConfirmedPairings.Confirm(_host, pairingId);
        await _host.Unpair(deviceId);

        // Act / Assert
        await AssertExpired(pairingId);
    }

    [Test]
    public async Task GetPairingRequest_ReturnsExpired_WhenConfirmedWithoutIdentity()
    {
        // Arrange
        var pairingId = await Start();
        await ConfirmedPairings.ConfirmWithoutIdentity(_host, pairingId);

        // Act / Assert
        await AssertExpired(pairingId);
    }

    [Test]
    public async Task GetPairingRequest_ReturnsNotFound_WhenIdIsUnknown()
    {
        // Arrange
        await PollForStatus(await Start(), "pending");

        // Act / Assert
        await AssertPoll(Guid.NewGuid(), DefaultNetwork, HttpStatusCode.NotFound);
    }

    [Test]
    public async Task GetPairingRequest_ReturnsNotFound_WhenIdBelongsToDevice()
    {
        // Arrange
        await PollForStatus(await Start(), "pending");
        var device = RegisteredDevices.Create(Guid.NewGuid());
        await RegisteredDevices.Save(_host.Factory.Services, device);

        // Act / Assert
        await AssertPoll(device.Id, DefaultNetwork, HttpStatusCode.NotFound);
    }

    [Test]
    public async Task GetPairingRequest_ReturnsTooManyRequests_WhenPairingExceedsLimit()
    {
        // Arrange
        const string Network = "192.0.2.41";
        var first = await Start(Network);
        var second = await Start(Network);
        for (var index = 0; index < 30; index++)
            await AssertPoll(first, Network, HttpStatusCode.OK);

        // Act / Assert
        await AssertPollRejected(first, Network);
        await AssertPoll(second, Network, HttpStatusCode.OK);
    }

    [Test]
    public async Task GetPairingRequest_ReturnsTooManyRequests_WhenNetworkExceedsLimit()
    {
        // Arrange
        const string ExhaustedNetwork = "192.0.2.42";
        const string FreshNetwork = "192.0.2.43";
        var unusedId = Guid.NewGuid();
        await FillPollNetworkQuota(ExhaustedNetwork);

        // Act
        await AssertPollRejected(unusedId, ExhaustedNetwork);

        // Assert
        // The rejected request must not spend any of this ID's 30 permits.
        for (var index = 0; index < 30; index++)
            await AssertPoll(unusedId, FreshNetwork, HttpStatusCode.NotFound);
        await AssertPollRejected(unusedId, FreshNetwork);
    }

    [Test]
    public async Task GetPairingRequest_ChargesNetworkOnce_WhenPairingLimitRejects()
    {
        // Arrange
        const string Network = "192.0.2.45";
        const string OtherNetwork = "192.0.2.46";
        var first = await Start(Network);
        var second = await Start(Network);
        var third = await Start(Network);

        // Act / Assert
        await UsePairingQuota(first, Network);
        for (var batch = 0; batch < 19; batch++)
            await Task.WhenAll(Enumerable.Range(0, 15).Select(_ => AssertPollRejected(first, Network)));
        await UsePairingQuota(second, Network);
        await AssertPollRejected(second, Network);
        for (var request = 347; request <= 600; request++)
            await AssertPoll(Guid.NewGuid(), Network, HttpStatusCode.NotFound);

        await AssertPollRejected(third, Network);
        await AssertPoll(third, OtherNetwork, HttpStatusCode.OK);
    }

    [Test]
    public async Task StartAndReport_KeepTheirOwnLimits_WhenPollNetworkIsExhausted()
    {
        // Arrange
        const string Network = "192.0.2.44";
        await FillPollNetworkQuota(Network);
        await AssertPollRejected(Guid.NewGuid(), Network);

        // Act / Assert
        await _host.FillStartQuota(_ => Network);
        using var rejected = await _host.Start(Network);
        AssertRateLimit(rejected);
        await AssertReportLimit(Network);
    }

    [Test]
    public async Task GetHealth_KeepsExistingGlobalLimit_WhenPollLimiterIsInstalled()
    {
        // Arrange
        await PollForStatus(await Start(), "pending");

        // Act
        using var first = await _host.Client.GetAsync(Health, Cancellation);
        using var second = await _host.Client.GetAsync(Health, Cancellation);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertRateLimit(second);
    }

    private void ConfigureExistingLimiter(IServiceCollection services) =>
        services.Configure<RateLimiterOptions>(options => options.GlobalLimiter = _existingLimiter);

    private static RateLimitPartition<bool> HealthPartition(HttpContext context) =>
        context.Request.Path == Health
            ? RateLimitPartition.GetFixedWindowLimiter(true, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 1,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            })
            : RateLimitPartition.GetNoLimiter(false);

    private async Task<Guid> Start(string network = DefaultNetwork)
    {
        using var response = await _host.Start(network);
        var body = await StartPairingTests.ReadBody(response);
        return body["pairingId"]!.GetValue<Guid>();
    }

    private async Task AssertExpired(Guid pairingId)
    {
        var body = await PollForStatus(pairingId, "expired");
        AssertNoPendingFields(body);
        body.ContainsKey("identity").ShouldBeFalse();
    }

    private async Task<JsonObject> PollForStatus(Guid pairingId, string status) =>
        ParseStatus(await PollBody(pairingId), status);

    private async Task<string> PollBody(Guid pairingId)
    {
        using var response = await Poll(pairingId, DefaultNetwork);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync(Cancellation);
    }

    private static JsonObject ParseStatus(string rawBody, string status)
    {
        var body = JsonNode.Parse(rawBody).ShouldBeOfType<JsonObject>();
        body["status"]!.GetValue<string>().ShouldBe(status);
        return body;
    }

    private static void AssertNoPendingFields(JsonObject body)
    {
        body.ContainsKey("expiresAt").ShouldBeFalse();
        body.ContainsKey("interval").ShouldBeFalse();
    }

    private static void AssertIdentity(JsonObject identity, DeviceIdentityModel expected)
    {
        identity
            .Select(field => field.Key)
            .ShouldBe(
                ["deviceId", "subject", "keyId", "tokenEndpoint", "assertionAudience", "scopes"],
                ignoreOrder: true
            );
        identity["deviceId"]!.GetValue<Guid>().ShouldBe(expected.DeviceId);
        identity["subject"]!.GetValue<string>().ShouldBe(expected.Subject);
        identity["keyId"]!.GetValue<string>().ShouldBe(expected.KeyId);
        identity["tokenEndpoint"]!.GetValue<string>().ShouldBe(expected.TokenEndpoint.OriginalString);
        identity["assertionAudience"]!.GetValue<string>().ShouldBe(expected.AssertionAudience);
        identity["scopes"]
            .ShouldBeOfType<JsonArray>()
            .Select(item => item!.GetValue<string>())
            .ShouldBe(expected.Scopes);
    }

    private async Task FillPollNetworkQuota(string network)
    {
        for (var index = 0; index < 600; index++)
            await AssertPoll(Guid.NewGuid(), network, HttpStatusCode.NotFound);
    }

    private async Task UsePairingQuota(Guid pairingId, string network)
    {
        for (var request = 1; request <= 30; request++)
        {
            using var response = await Poll(pairingId, network);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, $"Pairing permit {request} should be available.");
        }
    }

    private async Task AssertPoll(Guid pairingId, string network, HttpStatusCode status)
    {
        using var response = await Poll(pairingId, network);
        response.StatusCode.ShouldBe(status);
    }

    private async Task AssertPollRejected(Guid pairingId, string network)
    {
        using var response = await Poll(pairingId, network);
        AssertRateLimit(response);
    }

    private async Task<HttpResponseMessage> Poll(Guid pairingId, string network)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{PairingTestHost.Requests}/{pairingId}");
        request.Headers.Add(RemoteAddressStartupFilter.Header, network);
        return await _host.Client.SendAsync(request, Cancellation);
    }

    private async Task AssertReportLimit(string network)
    {
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var device = await RegisteredDevices.Register(_host, familyId);
        for (var index = 0; index < 6; index++)
        {
            using var accepted = await Report(device.Token, network);
            accepted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
        using var rejected = await Report(device.Token, network);
        AssertRateLimit(rejected);
    }

    private Task<HttpResponseMessage> Report(string token, string network)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/devices/me/client")
        {
            Content = JsonContent.Create(new ReportClientRequest("Windows 11", "1.2.3")),
        };
        request.Headers.Add(RemoteAddressStartupFilter.Header, network);
        return _host.Send(request, token);
    }

    private static void AssertRateLimit(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldNotBeNull().ShouldBeGreaterThan(TimeSpan.Zero);
    }
}
