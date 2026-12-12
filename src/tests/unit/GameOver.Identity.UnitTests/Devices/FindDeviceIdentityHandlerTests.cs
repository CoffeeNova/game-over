using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Application.Devices.FindDeviceIdentity;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Domain.Devices;

namespace GameOver.Identity.UnitTests.Devices;

public sealed class FindDeviceIdentityHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);
    private readonly Guid _deviceId = Guid.NewGuid();
    private IReadRepository<DeviceIdentity> _identities = null!;
    private FindDeviceIdentityHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _identities = Substitute.For<IReadRepository<DeviceIdentity>>();
        _handler = new FindDeviceIdentityHandler(_identities, new FakeMachineIdentities());
    }

    [Test]
    public async Task Handle_ReturnsSignInData_WhenIdentityIsActive()
    {
        // Arrange
        Stored();

        // Act
        var result = await Handle();

        // Assert
        var model = result.Value.ShouldBeOfType<DeviceIdentityModel>();
        model.DeviceId.ShouldBe(_deviceId);
        model.Subject.ShouldBe("subject-1");
        model.KeyId.ShouldBe("key-1");
        model.TokenEndpoint.ShouldBe(FakeMachineIdentities.SignIn.TokenEndpoint);
        model.AssertionAudience.ShouldBe(FakeMachineIdentities.SignIn.AssertionAudience);
        model.Scopes.ShouldBe(FakeMachineIdentities.SignIn.Scopes);
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenIdentityIsDeactivated()
    {
        // Arrange
        Stored().Deactivate(_now);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenIdentityDoesNotExist()
    {
        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
    }

    private async Task<FindDeviceIdentityResult> Handle() =>
        await _handler.Handle(new FindDeviceIdentityQuery(_deviceId), CancellationToken.None);

    private DeviceIdentity Stored()
    {
        var key = (DevicePublicKey)DevicePublicKey.Parse(TestKeys.Rsa2048).Value!;
        var account = new MachineAccount("https://issuer.test", "subject-1", "key-1");
        var identity = DeviceIdentity.Create(_deviceId, Guid.NewGuid(), key, account, _now);
        _identities.GetById(_deviceId, Arg.Any<CancellationToken>()).Returns(identity);
        return identity;
    }
}
