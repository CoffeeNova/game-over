using System.Text.Json.Nodes;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Domain.Pairing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class StartPairingCollisionTests
{
    [Test]
    public async Task PostPairingRequests_ReturnsCreatedWithNewCode_WhenCodeIsTaken()
    {
        // Arrange
        const string Network = "192.0.2.50";
        var generator = Substitute.For<IUserCodeGenerator>();
        generator.Generate().Returns(UserCode.From("BCDFGHJK"), UserCode.From("BCDFGHJK"), UserCode.From("LMNPQRST"));
        await using var host = await PairingTestHost.Create(configure: services => services.AddSingleton(generator));
        using var first = await host.Start(Network);
        var firstBody = await PairingTestHost.ReadBody(first);

        // Act
        using var second = await host.Start(Network);

        // Assert
        var secondBody = await PairingTestHost.ReadBody(second);
        AssertDifferentPairings(firstBody, secondBody);
        generator.Received(3).Generate();
        var count = await host.CountPairings();
        count.ShouldBe(2);
    }

    private static void AssertDifferentPairings(JsonObject first, JsonObject second)
    {
        first["userCode"]!.GetValue<string>().ShouldBe("BCDF-GHJK");
        second["userCode"]!.GetValue<string>().ShouldBe("LMNP-QRST");
        second["pairingId"]!.GetValue<Guid>().ShouldNotBe(first["pairingId"]!.GetValue<Guid>());
    }
}
