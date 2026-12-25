using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Families.Contracts.Children;
using GameOver.Policies.Application.Limits;
using GameOver.Policies.Application.Limits.Models;
using GameOver.Policies.Application.Limits.SavePolicy;
using GameOver.Policies.Domain.Limits;
using GameOver.Shared.Policy.Limits;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using static GameOver.Policies.UnitTests.Limits.TestLimits;

namespace GameOver.Policies.UnitTests.Limits;

public sealed class SavePolicyHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly DailyLimits _hour = EveryDay(60);
    private readonly Guid _familyId = Guid.NewGuid();
    private readonly Guid _childId = Guid.NewGuid();
    private readonly Guid _deviceId = Guid.NewGuid();
    private readonly Guid _parentId = Guid.NewGuid();
    private IChildProfiles _children = null!;
    private IChildDevices _devices = null!;
    private IRepository<ChildPolicy> _policies = null!;
    private IRepository<ChildPolicyVersion> _versions = null!;
    private IPolicyCommits _commits = null!;
    private ISavedPolicyCheck _savedCheck = null!;
    private SavePolicyHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _children = Substitute.For<IChildProfiles>();
        _devices = Substitute.For<IChildDevices>();
        _policies = Substitute.For<IRepository<ChildPolicy>>();
        _versions = Substitute.For<IRepository<ChildPolicyVersion>>();
        _commits = Substitute.For<IPolicyCommits>();
        _children.FindFamily(_childId, Cancellation).Returns(_familyId);
        _devices.List(_familyId, _childId, Cancellation).Returns([_deviceId]);
        _commits.Commit(Cancellation).Returns(new PolicyCommitted());
        _savedCheck = Substitute.For<ISavedPolicyCheck>();
        _savedCheck.Run(Arg.Any<ChildPolicy>(), CancellationToken.None).Returns(new SavedPolicyKept());
        _handler = CreateHandler();
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenChildIsUnknown()
    {
        // Arrange
        _children.FindFamily(_childId, Cancellation).Returns((Guid?)null);

        // Act
        var result = await Save([CurrentTag()], [_deviceId]);

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        _devices.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsPolicyChanged_WhenNoTagIsCurrent()
    {
        // Act
        var result = await Save(["0.other"], [_deviceId]);

        // Assert
        result.Value.ShouldBeOfType<PolicyChangedError>();
        await _commits.DidNotReceive().Commit(Cancellation);
    }

    [Test]
    public async Task Handle_ReturnsPolicyChanged_WhenTagIsStaleAndDevicesDiffer()
    {
        // Act
        var result = await Save(["0.other"], [Guid.NewGuid()]);

        // Assert
        result.Value.ShouldBeOfType<PolicyChangedError>();
    }

    [Test]
    public async Task Handle_SavesPolicy_WhenOneOfSeveralTagsIsCurrent()
    {
        // Act
        var result = await Save(["0.other", CurrentTag()], [_deviceId]);

        // Assert
        var model = result.Value.ShouldBeOfType<ChildPolicyModel>();
        model.Shared.ShouldBe(_hour);
        model.Devices.ShouldBe([new(_deviceId, _hour)]);
        model.Tag.ShouldBe(PolicyTag.For(1, [_deviceId]));
        _policies.Received(1).Add(Arg.Is<ChildPolicy>(policy => policy.ChildId == _childId));
        await _commits.Received(1).Commit(Cancellation);
    }

    [Test]
    public async Task Handle_SavesSharedLimit_WhenChildHasNoDevice()
    {
        // Arrange
        _devices.List(_familyId, _childId, Cancellation).Returns([]);

        // Act
        var result = await Save([PolicyTag.For(0, [])], []);

        // Assert
        var model = result.Value.ShouldBeOfType<ChildPolicyModel>();
        model.Shared.ShouldBe(_hour);
        model.Devices.ShouldBeEmpty();
        await _commits.Received(1).Commit(Cancellation);
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenChildIsRemovedDuringSave()
    {
        // Arrange
        _savedCheck.Run(Arg.Any<ChildPolicy>(), CancellationToken.None).Returns(new NotFoundError());

        // Act
        var result = await Save([CurrentTag()], [_deviceId]);

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
    }

    [TestCase(DeviceSet.Missing)]
    [TestCase(DeviceSet.Extra)]
    [TestCase(DeviceSet.Repeated)]
    [TestCase(DeviceSet.Foreign)]
    public async Task Handle_ReturnsValidationError_WhenDevicesDiffer(DeviceSet set)
    {
        // Arrange
        Guid[] deviceIds = set switch
        {
            DeviceSet.Missing => [],
            DeviceSet.Extra => [_deviceId, Guid.NewGuid()],
            DeviceSet.Repeated => [_deviceId, _deviceId],
            _ => [Guid.NewGuid()],
        };

        // Act
        var result = await Save([CurrentTag()], deviceIds);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
        await _commits.DidNotReceive().Commit(Cancellation);
    }

    [Test]
    public async Task Handle_DoesNotCommit_WhenNothingChanged()
    {
        // Arrange
        var policy = ChildPolicy.Create(_familyId, _childId);
        policy.Replace(_hour, [new(_deviceId, _hour)], _parentId, _now);
        Stored(policy);
        var tag = PolicyTag.For(1, [_deviceId]);

        // Act
        var result = await Save([tag], [_deviceId]);

        // Assert
        result.Value.ShouldBeOfType<ChildPolicyModel>().Tag.ShouldBe(tag);
        await _commits.DidNotReceive().Commit(Cancellation);
        _versions.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsPolicyChanged_WhenCommitConflicts()
    {
        // Arrange
        _commits.Commit(Cancellation).Returns(new PolicyChangedError());

        // Act
        var result = await Save([CurrentTag()], [_deviceId]);

        // Assert
        result.Value.ShouldBeOfType<PolicyChangedError>();
    }

    [Test]
    public async Task Handle_ReadsPolicyBeforeDevices_WhenCalled()
    {
        // Act
        await Save([CurrentTag()], [_deviceId]);

        // Assert
        Received.InOrder(() =>
        {
            _policies.FirstOrDefault(Arg.Any<ISpecification<ChildPolicy>>(), Cancellation);
            _devices.List(_familyId, _childId, Cancellation);
        });
    }

    [Test]
    public async Task Handle_StoresParentAndTime_WhenPolicyChanges()
    {
        // Act
        await Save([CurrentTag()], [_deviceId]);

        // Assert
        _versions
            .Received(1)
            .Add(Arg.Is<ChildPolicyVersion>(version => version.ChangedBy == _parentId && version.ChangedAt == _now));
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private SavePolicyHandler CreateHandler()
    {
        var caller = Substitute.For<ICallerContext>();
        caller.Caller.Returns(new ParentCaller(_parentId));
        return new SavePolicyHandler(
            _children,
            _devices,
            _policies,
            _versions,
            _commits,
            _savedCheck,
            caller,
            new FakeTimeProvider(_now),
            new FakeLogger<SavePolicyHandler>()
        );
    }

    private string CurrentTag() => PolicyTag.For(0, [_deviceId]);

    private void Stored(ChildPolicy policy) =>
        _policies.FirstOrDefault(Arg.Any<ISpecification<ChildPolicy>>(), Cancellation).Returns(policy);

    private ValueTask<SavePolicyResult> Save(IReadOnlyList<string> tags, IReadOnlyList<Guid> deviceIds) =>
        _handler.Handle(
            new SavePolicyCommand(_childId, tags, _hour, [.. deviceIds.Select(id => new DeviceLimits(id, _hour))]),
            Cancellation
        );

    public enum DeviceSet
    {
        Missing,
        Extra,
        Repeated,
        Foreign,
    }
}
