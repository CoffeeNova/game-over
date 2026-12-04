using System.Net;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OpenIddictSpike.Server;

namespace OpenIddictSpike.FlowTests;

public sealed class RefreshTokenTests
{
    private static readonly Dictionary<string, string> _noReuseLeeway = new()
    {
        ["Spike:RefreshTokenReuseLeewaySeconds"] = "0",
    };

    private readonly List<SpikeFactory> _factories = [];

    [TearDown]
    public async Task DisposeServers()
    {
        foreach (var factory in _factories)
            await factory.DisposeAsync();
        _factories.Clear();
    }

    [Test]
    public async Task Refresh_RotatesRefreshToken_OnEveryUse()
    {
        // Arrange
        var factory = Server(_noReuseLeeway);
        using var client = factory.CreateClient();
        var paired = await Flows.PairDevice(factory);

        // Act
        var first = await Flows.Refresh(client, SpikeClients.WindowsDevice, paired.RefreshToken!);
        var second = await Flows.Refresh(client, SpikeClients.WindowsDevice, first.RefreshToken!);

        // Assert
        first.Error.ShouldBeNull(first.ErrorDescription);
        second.Error.ShouldBeNull(second.ErrorDescription);
        first.RefreshToken.ShouldNotBe(paired.RefreshToken);
        second.RefreshToken.ShouldNotBe(first.RefreshToken);
        (await Flows.Me(client, second.AccessToken!)).Kind.ShouldBe("device");
    }

    [Test]
    public async Task Refresh_RevokesWholeTokenChain_WhenRedeemedTokenIsReused()
    {
        // Arrange
        var factory = Server(_noReuseLeeway);
        using var client = factory.CreateClient();
        var paired = await Flows.PairDevice(factory);
        var rotated = await Flows.Refresh(client, SpikeClients.WindowsDevice, paired.RefreshToken!);

        // Act: an attacker replays the stolen, already redeemed token.
        var replay = await Flows.Refresh(client, SpikeClients.WindowsDevice, paired.RefreshToken!);
        var legitimate = await Flows.Refresh(client, SpikeClients.WindowsDevice, rotated.RefreshToken!);

        // Assert
        replay.Error.ShouldBe("invalid_grant");
        legitimate.Error.ShouldBe("invalid_grant", "reuse detection revokes the rotated token too");
    }

    [Test]
    public async Task Refresh_AllowsReuse_WithinDefaultLeeway()
    {
        // Arrange: no leeway setting, so OpenIddict's default applies (concurrent refresh requests).
        var factory = Server();
        using var client = factory.CreateClient();
        var paired = await Flows.PairDevice(factory);
        await Flows.Refresh(client, SpikeClients.WindowsDevice, paired.RefreshToken!);

        // Act
        var reused = await Flows.Refresh(client, SpikeClients.WindowsDevice, paired.RefreshToken!);

        // Assert
        reused.Error.ShouldBeNull(reused.ErrorDescription);
    }

    [Test]
    public async Task Refresh_ReturnsInvalidGrant_WhenAuthorizationIsRevoked()
    {
        // Arrange: revoking the device's authorization is what removing a device (E04-F04) will do.
        var factory = Server();
        using var client = factory.CreateClient();
        var paired = await Flows.PairDevice(factory);
        var deviceId = (await Flows.Me(client, paired.AccessToken!)).Subject!;
        await RevokeAuthorizations(factory, deviceId);

        // Act
        var refreshed = await Flows.Refresh(client, SpikeClients.WindowsDevice, paired.RefreshToken!);

        // Assert
        refreshed.Error.ShouldBe("invalid_grant");
    }

    [Test]
    public async Task AccessToken_StaysValidUntilExpiry_WhenAuthorizationIsRevoked()
    {
        // Arrange: default validation does not look up the database per request.
        var factory = Server();
        using var client = factory.CreateClient();
        var paired = await Flows.PairDevice(factory);
        var deviceId = (await Flows.Me(client, paired.AccessToken!)).Subject!;
        await RevokeAuthorizations(factory, deviceId);

        // Act
        using var response = await Flows.CallMe(client, paired.AccessToken!);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task RefreshToken_UsesPerClientSlidingLifetime()
    {
        // Arrange
        var factory = Server();
        using var client = factory.CreateClient();
        var device = await Flows.PairDevice(factory);
        var deviceId = (await Flows.Me(client, device.AccessToken!)).Subject!;
        var parent = await Flows.SignInWebPanel(factory);
        var parentId = (await Flows.Me(client, parent.AccessToken!)).Subject!;
        var firstDeviceExpiry = await LatestRefreshTokenExpiry(factory, deviceId);
        var firstParentExpiry = await LatestRefreshTokenExpiry(factory, parentId);

        // Act: refreshing later issues a token whose lifetime starts again (sliding). Stored dates have whole seconds.
        await Task.Delay(TimeSpan.FromSeconds(2));
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);
        await Flows.Refresh(client, SpikeClients.WindowsDevice, device.RefreshToken!);
        await Flows.Refresh(client, SpikeClients.WebPanel, parent.RefreshToken!);

        // Assert
        var deviceExpiry = await LatestRefreshTokenExpiry(factory, deviceId);
        var parentExpiry = await LatestRefreshTokenExpiry(factory, parentId);
        deviceExpiry.ShouldBeGreaterThan(firstDeviceExpiry);
        parentExpiry.ShouldBeGreaterThan(firstParentExpiry);
        deviceExpiry.ShouldBeInRange(
            before + SpikeClients.DeviceRefreshTokenLifetime,
            before + SpikeClients.DeviceRefreshTokenLifetime + TimeSpan.FromMinutes(1)
        );
        parentExpiry.ShouldBeInRange(
            before + SpikeClients.ParentRefreshTokenLifetime,
            before + SpikeClients.ParentRefreshTokenLifetime + TimeSpan.FromMinutes(1)
        );
    }

    private SpikeFactory Server(Dictionary<string, string>? settings = null)
    {
        var factory = new SpikeFactory(PostgresFixture.NewDatabase(), settings);
        _factories.Add(factory);
        return factory;
    }

    private static async Task RevokeAuthorizations(SpikeFactory factory, string subject)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var authorizations = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
        var revoked = 0;
        await foreach (var authorization in authorizations.FindBySubjectAsync(subject))
        {
            (await authorizations.TryRevokeAsync(authorization)).ShouldBeTrue();
            revoked++;
        }

        revoked.ShouldBeGreaterThan(0, "the device code flow creates an ad-hoc authorization for the device");
    }

    private static async Task<DateTimeOffset> LatestRefreshTokenExpiry(SpikeFactory factory, string subject)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        DateTimeOffset? latest = null;
        await foreach (var token in tokens.FindBySubjectAsync(subject))
        {
            var type = await tokens.GetTypeAsync(token);
            if (type is null || !type.Contains("refresh_token", StringComparison.Ordinal))
                continue;
            var expiry = await tokens.GetExpirationDateAsync(token);
            if (expiry > latest || latest is null)
                latest = expiry;
        }

        return latest ?? throw new InvalidOperationException("No refresh token stored for the subject.");
    }
}
