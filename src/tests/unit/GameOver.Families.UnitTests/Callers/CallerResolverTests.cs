using System.Security.Claims;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.Families.Application.Callers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Families.UnitTests.Callers;

[TestFixture]
public sealed class CallerResolverTests
{
    private IFamilyMemberships _memberships = null!;
    private ICallerContextWriter _writer = null!;
    private FakeLogger<CallerResolver> _logger = null!;
    private CallerResolver _resolver = null!;

    [SetUp]
    public void SetUp()
    {
        _memberships = Substitute.For<IFamilyMemberships>();
        _writer = Substitute.For<ICallerContextWriter>();
        _logger = new FakeLogger<CallerResolver>();
        _resolver = new CallerResolver(_memberships, _writer, _logger);
    }

    [Test]
    public async Task Resolve_SetsAnonymous_WhenNoCallerIdentity()
    {
        // Arrange
        var user = new ClaimsPrincipal();

        // Act
        await _resolver.Resolve(user, CancellationToken);

        // Assert
        _writer.Received(1).Initialize(Arg.Any<AnonymousCaller>(), Arg.Is<IReadOnlyList<Guid>>(ids => ids.Count == 0));
        await _memberships.DidNotReceiveWithAnyArgs().ListFamilyIdsOfParent(default, default);
    }

    [Test]
    public async Task Resolve_SetsParentWithNoFamilies_WhenParentHasNoMembership()
    {
        // Arrange
        var parentId = Guid.NewGuid();
        _memberships.ListFamilyIdsOfParent(parentId, CancellationToken).Returns([]);

        // Act
        await _resolver.Resolve(Parent(parentId), CancellationToken);

        // Assert
        _writer.Received(1).Initialize(new ParentCaller(parentId), Arg.Is<IReadOnlyList<Guid>>(ids => ids.Count == 0));
    }

    [Test]
    public async Task Resolve_SetsParentWithFamilies_WhenParentIsMemberOfTwoFamilies()
    {
        // Arrange
        var parentId = Guid.NewGuid();
        Guid[] families = [Guid.NewGuid(), Guid.NewGuid()];
        _memberships.ListFamilyIdsOfParent(parentId, CancellationToken).Returns(families);

        // Act
        await _resolver.Resolve(Parent(parentId), CancellationToken);

        // Assert
        _writer
            .Received(1)
            .Initialize(new ParentCaller(parentId), Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(families)));
    }

    [Test]
    public async Task Resolve_SetsDeviceWithItsFamily_WhenDeviceHasFamily()
    {
        // Arrange
        var deviceId = Guid.NewGuid();
        var familyId = Guid.NewGuid();

        // Act
        await _resolver.Resolve(Device(deviceId, familyId), CancellationToken);

        // Assert
        Guid[] expected = [familyId];
        _writer
            .Received(1)
            .Initialize(new DeviceCaller(deviceId), Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(expected)));
        await _memberships.DidNotReceiveWithAnyArgs().ListFamilyIdsOfParent(default, default);
    }

    [Test]
    public async Task Resolve_SetsAnonymousAndLogsWarning_WhenDeviceHasNoFamily()
    {
        // Arrange
        var deviceId = Guid.NewGuid();
        var user = Device(deviceId, null);

        // Act
        await _resolver.Resolve(user, CancellationToken);

        // Assert
        _writer.Received(1).Initialize(Arg.Any<AnonymousCaller>(), Arg.Is<IReadOnlyList<Guid>>(ids => ids.Count == 0));
        var warning = _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Warning);
        warning.Message.ShouldContain(deviceId.ToString());
    }

    [Test]
    public async Task Resolve_SetsAnonymousAndLogsWarning_WhenBothParentAndDeviceArePresent()
    {
        // Arrange
        var parentId = Guid.NewGuid();
        var deviceId = Guid.NewGuid();
        var user = new ClaimsPrincipal([ParentIdentity(parentId), DeviceIdentity(deviceId, Guid.NewGuid())]);

        // Act
        await _resolver.Resolve(user, CancellationToken);

        // Assert
        _writer.Received(1).Initialize(Arg.Any<AnonymousCaller>(), Arg.Is<IReadOnlyList<Guid>>(ids => ids.Count == 0));
        await _memberships.DidNotReceiveWithAnyArgs().ListFamilyIdsOfParent(default, default);
        var warning = _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Warning);
        warning.Message.ShouldContain(parentId.ToString());
        warning.Message.ShouldContain(deviceId.ToString());
    }

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    private static ClaimsPrincipal Parent(Guid parentId) => new(ParentIdentity(parentId));

    private static ClaimsPrincipal Device(Guid deviceId, Guid? familyId) => new(DeviceIdentity(deviceId, familyId));

    private static ClaimsIdentity ParentIdentity(Guid parentId) =>
        new([new Claim("gameover_parent_id", parentId.ToString())], "GameOver.Parent");

    private static ClaimsIdentity DeviceIdentity(Guid deviceId, Guid? familyId)
    {
        List<Claim> claims = [new("gameover_device_id", deviceId.ToString())];
        if (familyId is { } id)
            claims.Add(new Claim("gameover_device_family_id", id.ToString()));
        return new ClaimsIdentity(claims, "GameOver.Device");
    }
}
