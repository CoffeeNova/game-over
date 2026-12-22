using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Devices.ListFamilyDevices;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.UnitTests.Devices;

public sealed class ListFamilyDevicesHandlerTests
{
    [Test]
    public async Task Handle_ReturnsNotFound_WhenParentIsNotMember()
    {
        // Arrange
        var devices = Substitute.For<IReadRepository<Device>>();
        var caller = Substitute.For<ICallerContext>();
        caller.Caller.Returns(new ParentCaller(Guid.NewGuid()));
        caller.FamilyIds.Returns([Guid.NewGuid()]);
        var handler = new ListFamilyDevicesHandler(devices, caller);

        // Act
        var result = await handler.Handle(
            new ListFamilyDevicesQuery(Guid.NewGuid()),
            TestContext.CurrentContext.CancellationToken
        );

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        devices.ReceivedCalls().ShouldBeEmpty();
    }
}
