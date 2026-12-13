using System.Security.Claims;
using GameOver.Identity.Contracts.Devices;

namespace GameOver.Identity.UnitTests.Devices;

public sealed class DevicePrincipalExtensionsTests
{
    [Test]
    public void DeviceId_ReturnsGuid_WhenDeviceIdentityHoldsIt()
    {
        // Arrange
        var id = Guid.NewGuid();
        var principal = Principal(DeviceIdentity("gameover_device_id", id.ToString()));

        // Act
        var result = principal.DeviceId;

        // Assert
        result.ShouldBe(id);
    }

    [Test]
    public void DeviceFamilyId_ReturnsGuid_WhenDeviceIdentityHoldsIt()
    {
        // Arrange
        var id = Guid.NewGuid();
        var principal = Principal(DeviceIdentity("gameover_device_family_id", id.ToString()));

        // Act
        var result = principal.DeviceFamilyId;

        // Assert
        result.ShouldBe(id);
    }

    [Test]
    public void DeviceId_ReturnsNull_WhenClaimIsOnlyInTokenIdentity()
    {
        // Arrange
        var claim = new Claim("gameover_device_id", Guid.NewGuid().ToString());
        var principal = Principal(new ClaimsIdentity([claim], "Federation"));

        // Act
        var result = principal.DeviceId;

        // Assert
        result.ShouldBeNull();
    }

    [Test]
    public void DeviceId_ReturnsRegistryValue_WhenTokenIdentityHasUpperCaseForgedClaim()
    {
        // Arrange
        var registryId = Guid.NewGuid();
        var forged = new Claim("GAMEOVER_DEVICE_ID", Guid.NewGuid().ToString());
        var principal = Principal(
            new ClaimsIdentity([forged], "Federation"),
            DeviceIdentity("gameover_device_id", registryId.ToString())
        );

        // Act
        var result = principal.DeviceId;

        // Assert
        result.ShouldBe(registryId);
    }

    [Test]
    public void DeviceId_ReturnsNull_WhenClaimIsMalformed()
    {
        // Arrange
        var principal = Principal(DeviceIdentity("gameover_device_id", "invalid"));

        // Act
        var result = principal.DeviceId;

        // Assert
        result.ShouldBeNull();
    }

    private static ClaimsIdentity DeviceIdentity(string type, string value) =>
        new([new Claim(type, value)], "GameOver.Device");

    private static ClaimsPrincipal Principal(params ClaimsIdentity[] identities) => new(identities);
}
