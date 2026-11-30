using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Diagnostics.Ping;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Host.IntegrationTests;

public sealed class MediatorPipelineTests
{
    [Test]
    public async Task Send_SavesDevicesUnitOfWork_WhenPingSucceeds()
    {
        // Arrange
        var unitOfWork = Substitute.For<IUnitOfWork>();
        await using var factory = CreateFactory(unitOfWork);
        await using var scope = factory.Services.CreateAsyncScope();

        // Act
        var result = await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new PingCommand(Reject: false));

        // Assert
        result.Value.ShouldBeOfType<Pong>();
        await unitOfWork.Received(1).SaveChanges(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Send_DoesNotSave_WhenPingIsRejected()
    {
        // Arrange
        var unitOfWork = Substitute.For<IUnitOfWork>();
        await using var factory = CreateFactory(unitOfWork);
        await using var scope = factory.Services.CreateAsyncScope();

        // Act
        var result = await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new PingCommand(Reject: true));

        // Assert
        result.Value.ShouldBeOfType<PingRejectedError>();
        await unitOfWork.DidNotReceive().SaveChanges(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Send_LogsCommandName_WhenPingIsSent()
    {
        // Arrange
        await using var factory = CreateFactory(Substitute.For<IUnitOfWork>());
        await using var scope = factory.Services.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new PingCommand(Reject: false));

        // Assert
        factory
            .Services.GetRequiredService<FakeLogCollector>()
            .GetSnapshot()
            .ShouldContain(record => record.Message.Contains(nameof(PingCommand)));
    }

    private static GameOverFactory CreateFactory(IUnitOfWork unitOfWork) =>
        new(PostgresFixture.ConnectionString, services =>
        {
            services.AddKeyedScoped(DevicesModule.Key, (_, _) => unitOfWork);
            services.AddFakeLogging();
        });
}
