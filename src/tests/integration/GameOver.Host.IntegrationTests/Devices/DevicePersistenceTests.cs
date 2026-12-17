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
        var device = RegisteredDevices.Create(familyId);

        // Act
        await Save(device);

        // Assert
        await using var scope = CreateScope(familyId);
        var stored = await scope
            .ServiceProvider.GetRequiredService<IReadRepository<Device>>()
            .GetById(device.Id, CancellationToken);
        ShouldBeStored(stored.ShouldNotBeNull(), device.Id, familyId);
    }

    [Test]
    public async Task GetById_ReturnsNull_WhenReadThroughOtherFamilyScope()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var device = RegisteredDevices.Create(familyId);
        await Save(device);
        await using var scope = CreateScope(Guid.NewGuid());

        // Act
        var stored = await scope
            .ServiceProvider.GetRequiredService<IReadRepository<Device>>()
            .GetById(device.Id, CancellationToken);

        // Assert
        stored.ShouldBeNull();
    }

    [TestCase("2.0")]
    [TestCase(RegisteredDevices.ClientVersion)]
    public async Task SaveChanges_PreservesLastReportedVersionPair_WhenReportsReadBeforeEitherSave(string secondClient)
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var device = RegisteredDevices.Create(familyId);
        await Save(device);
        await using var firstScope = CreateDeviceScope(device);
        await using var secondScope = CreateDeviceScope(device);
        var first = new ReportClientCommand("Windows 10", "1.2.3");
        var second = new ReportClientCommand("Windows 11", secondClient);

        // Act
        await Report(firstScope, first);
        await Report(secondScope, second);
        await Save(firstScope);
        await Save(secondScope);

        // Assert
        await using var readScope = CreateDeviceScope(device);
        var stored = await Load(readScope, device.Id);
        stored.OsVersion.ShouldBe(second.OsVersion);
        stored.ClientVersion.ShouldBe(second.ClientVersion);
    }

    private static void ShouldBeStored(Device stored, Guid deviceId, Guid familyId)
    {
        stored.Id.ShouldBe(deviceId);
        stored.FamilyId.ShouldBe(familyId);
        stored.Name.ShouldBe(RegisteredDevices.Name);
        stored.Platform.ShouldBe(DevicePlatform.Windows);
        stored.OsVersion.ShouldBe(RegisteredDevices.OsVersion);
        stored.ClientVersion.ShouldBe(RegisteredDevices.ClientVersion);
        stored.CreatedAt.ShouldBe(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        stored.UpdatedAt.ShouldBe(stored.CreatedAt);
    }

    private AsyncServiceScope CreateDeviceScope(Device device) =>
        CreateScope(device.FamilyId, new DeviceCaller(device.Id));

    private Task Save(Device device) => RegisteredDevices.Save(Factory.ShouldNotBeNull().Services, device);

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
