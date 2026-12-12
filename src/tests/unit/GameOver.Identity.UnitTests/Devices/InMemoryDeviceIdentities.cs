using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Identity.Domain.Devices;

namespace GameOver.Identity.UnitTests.Devices;

// Rows become visible only after Commit, as with the module's unit of work after a successful command.
internal sealed class InMemoryDeviceIdentities
{
    private readonly List<DeviceIdentity> _pending = [];

    public InMemoryDeviceIdentities()
    {
        Repository = Substitute.For<IRepository<DeviceIdentity>>();
        Repository
            .GetById(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Stored.GetValueOrDefault(call.Arg<Guid>()));
        Repository
            .When(repository => repository.Add(Arg.Any<DeviceIdentity>()))
            .Do(call => _pending.Add(call.Arg<DeviceIdentity>()));
    }

    public IRepository<DeviceIdentity> Repository { get; }

    public Dictionary<Guid, DeviceIdentity> Stored { get; } = [];

    public void Commit()
    {
        foreach (var identity in _pending)
            Stored.Add(identity.Id, identity);
        _pending.Clear();
    }

    public void Rollback() => _pending.Clear();
}
