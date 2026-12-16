using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Domain.Devices;
using GameOver.Host.IntegrationTests.Migrations;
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

    private static Device CreateDevice(Guid familyId, DateTimeOffset createdAt) =>
        Device
            .Create(familyId, "Laptop", DevicePlatform.Windows, "Windows 11", "1.2.3", createdAt)
            .Value.ShouldBeOfType<Device>();

    private async Task Save(Device device, Guid familyId)
    {
        await using var scope = CreateScope(familyId);
        scope.ServiceProvider.GetRequiredService<IRepository<Device>>().Add(device);
        await scope
            .ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key)
            .SaveChanges(CancellationToken);
    }

    private AsyncServiceScope CreateScope(Guid familyId)
    {
        var scope = Factory.ShouldNotBeNull().Services.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [familyId]);
        return scope;
    }
}
