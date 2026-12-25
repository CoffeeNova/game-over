using System.Net;
using System.Text.Json.Nodes;
using GameOver.Host.IntegrationTests.RateLimiting;
using GameOver.Identity.Contracts.Devices;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class PairingStatusTests
{
    private PairingTestHost _host = null!;

    private const string DefaultNetwork = "192.0.2.40";

    [OneTimeSetUp]
    public async Task SetUp() => _host = await PairingTestHost.Create();

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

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
    public async Task GetPairingRequest_ReturnsPending_WhenPairingIsClaimed()
    {
        // Arrange
        var pairingId = await Start();
        var windowEnd = _host.Clock.GetUtcNow() + TimeSpan.FromMinutes(10);
        await ConfirmedPairings.Claim(_host, pairingId);
        _host.Clock.Advance(TimeSpan.FromMinutes(9));

        // Act
        var body = await PollForStatus(pairingId, "pending");

        // Assert
        body["expiresAt"]!.GetValue<DateTimeOffset>().ShouldBe(windowEnd);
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

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private async Task<Guid> Start(string network = DefaultNetwork)
    {
        using var response = await _host.Start(network);
        var body = await PairingTestHost.ReadBody(response);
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

    private async Task AssertPoll(Guid pairingId, string network, HttpStatusCode status)
    {
        using var response = await Poll(pairingId, network);
        response.StatusCode.ShouldBe(status);
    }

    private async Task AssertPollRejected(Guid pairingId, string network)
    {
        using var response = await Poll(pairingId, network);
        PairingTestHost.AssertRateLimit(response);
    }

    private async Task<HttpResponseMessage> Poll(Guid pairingId, string network)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{PairingTestHost.Requests}/{pairingId}");
        request.Headers.Add(RemoteAddressStartupFilter.Header, network);
        return await _host.Client.SendAsync(request, Cancellation);
    }
}
