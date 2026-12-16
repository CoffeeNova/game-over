using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Devices.Models;
using GameOver.Devices.Application.Devices.ReportClient;
using GameOver.Devices.Domain.Devices;
using GameOver.Host.IntegrationTests.Migrations;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class DevicePersistenceTests
{
    private GameOverFactory? Factory { get; set; }

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        Factory = new GameOverFactory(database.ConnectionString);
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        if (Factory is not null)
            await Factory.DisposeAsync();
    }

    [Test]
    public async Task SaveChanges_StoresDevice_WhenWrittenThroughOwnFamilyScope()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
        var device = CreateDevice(familyId, createdAt);

        // Act
        await Save(device, familyId);

        // Assert
        await using var scope = CreateScope(familyId);
        var stored = await scope
            .ServiceProvider.GetRequiredService<IReadRepository<Device>>()
            .GetById(device.Id, CancellationToken);
        stored.ShouldNotBeNull();
        stored.Id.ShouldBe(device.Id);
        stored.FamilyId.ShouldBe(familyId);
        stored.Name.ShouldBe("Laptop");
        stored.Platform.ShouldBe(DevicePlatform.Windows);
        stored.OsVersion.ShouldBe("Windows 11");
        stored.ClientVersion.ShouldBe("1.2.3");
        stored.CreatedAt.ShouldBe(createdAt);
    }

    [Test]
    public async Task GetById_ReturnsNull_WhenReadThroughOtherFamilyScope()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var device = CreateDevice(familyId, DateTimeOffset.UnixEpoch);
        await Save(device, familyId);
        await using var scope = CreateScope(Guid.NewGuid());

        // Act
        var stored = await scope
            .ServiceProvider.GetRequiredService<IReadRepository<Device>>()
            .GetById(device.Id, CancellationToken);

        // Assert
        stored.ShouldBeNull();
    }

    [TestCase("2.0")]
    [TestCase("1.2.3")]
    public async Task SaveChanges_PreservesLastReportedVersionPair_WhenReportsReadBeforeEitherSave(string secondClient)
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var device = CreateDevice(familyId, DateTimeOffset.UnixEpoch);
        await Save(device, familyId);
        await using var firstScope = CreateScope(familyId, new DeviceCaller(device.Id));
        await using var secondScope = CreateScope(familyId, new DeviceCaller(device.Id));
        var first = new ReportClientCommand("Windows 10", "1.2.3");
        var second = new ReportClientCommand("Windows 11", secondClient);

        // Act
        await Report(firstScope, first);
        await Report(secondScope, second);
        await Save(firstScope);
        await Save(secondScope);

        // Assert
        await using var readScope = CreateScope(familyId, new DeviceCaller(device.Id));
        var stored = await Load(readScope, device.Id);
        stored.OsVersion.ShouldBe(second.OsVersion);
        stored.ClientVersion.ShouldBe(second.ClientVersion);
    }

    private static Device CreateDevice(Guid familyId, DateTimeOffset createdAt) =>
        Device
            .Create(familyId, "Laptop", DevicePlatform.Windows, "Windows 11", "1.2.3", createdAt)
            .Value.ShouldBeOfType<Device>();

    private async Task Save(Device device, Guid familyId)
    {
        await using var scope = CreateScope(familyId);
        scope.ServiceProvider.GetRequiredService<IRepository<Device>>().Add(device);
        await Save(scope);
    }

    private static async Task Save(AsyncServiceScope scope)
    {
        await scope
            .ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key)
            .SaveChanges(CancellationToken);
    }

    private static async Task<Device> Load(AsyncServiceScope scope, Guid deviceId)
    {
        var device = await scope
            .ServiceProvider.GetRequiredService<IRepository<Device>>()
            .GetById(deviceId, CancellationToken);
        return device.ShouldNotBeNull();
    }

    private static async Task Report(AsyncServiceScope scope, ReportClientCommand command)
    {
        var handler = scope.ServiceProvider.GetRequiredService<
            ICommandHandler<ReportClientCommand, ReportClientResult>
        >();
        var result = await handler.Handle(command, CancellationToken);
        result.Value.ShouldBeOfType<DeviceModel>();
    }

    private AsyncServiceScope CreateScope(Guid familyId, Caller? caller = null)
    {
        var scope = Factory.ShouldNotBeNull().Services.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(caller ?? new ParentCaller(Guid.NewGuid()), [familyId]);
        return scope;
    }
}
