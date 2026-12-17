using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Infrastructure.Pairing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class StartPairingConfigurationTests
{
    [Test]
    public void CreateClient_ThrowsOptionsValidationException_WhenMaxPendingIsZero()
    {
        // Arrange
        var settings = new Dictionary<string, string?> { [PairingTestHost.CapacitySetting] = "0" };

        // Act
        var start = () =>
        {
            using var factory = new GameOverFactory(PostgresFixture.ConnectionString, settings: settings);
            using var client = factory.CreateClient();
        };

        // Assert
        var failure = Should.Throw<OptionsValidationException>(start);
        failure.OptionsName.ShouldBe(Options.DefaultName);
        failure.OptionsType.ShouldBe(typeof(PairingOptions));
    }

    [Test]
    public void GetRequiredService_ReturnsRandomUserCodeGenerator_WhenProductionServicesAreRegistered()
    {
        // Arrange
        using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var scope = factory.Services.CreateScope();

        // Act
        var generator = scope.ServiceProvider.GetRequiredService<IUserCodeGenerator>();

        // Assert
        generator.ShouldBeOfType<RandomUserCodeGenerator>();
    }
}
