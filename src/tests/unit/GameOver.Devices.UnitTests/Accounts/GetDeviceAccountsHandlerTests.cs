using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Accounts.GetDeviceAccounts;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class GetDeviceAccountsHandlerTests
{
    [Test]
    public async Task Handle_ReturnsNotFound_WhenDeviceIsNotVisible()
    {
        // Arrange
        var accounts = Substitute.For<IReadRepository<DeviceAccount>>();
        var handler = new GetDeviceAccountsHandler(Substitute.For<IReadRepository<Device>>(), accounts);

        // Act
        var result = await handler.Handle(
            new GetDeviceAccountsQuery(Guid.NewGuid()),
            TestContext.CurrentContext.CancellationToken
        );

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        accounts.ReceivedCalls().ShouldBeEmpty();
    }
}
