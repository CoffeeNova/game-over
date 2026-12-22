using System.Net;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class UnverifiedParentPairingTests
{
    private PairingTestHost _host = null!;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _host = await PairingTestHost.Create();
        _host.Issuer.EmailVerified = false;
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PostPairings_ReturnsForbidden_WhenEmailIsUnverified()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await PairingApi.Confirm(_host, parent, Guid.NewGuid(), PairingApi.UnknownCode);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task PostPreview_ReturnsForbidden_WhenEmailIsUnverified()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await PairingApi.Preview(_host, parent, Guid.NewGuid(), PairingApi.UnknownCode);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
