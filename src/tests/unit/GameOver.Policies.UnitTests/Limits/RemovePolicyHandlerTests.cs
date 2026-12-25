using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Families.Contracts.Children;
using GameOver.Policies.Application.Limits;
using GameOver.Policies.Application.Limits.RemovePolicy;
using GameOver.Policies.Domain.Limits;
using GameOver.Shared.Policy.Limits;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Policies.UnitTests.Limits;

public sealed class RemovePolicyHandlerTests
{
    private readonly ChildProfileRemoved _event = new(Guid.NewGuid(), Guid.NewGuid());
    private IRepository<ChildPolicy> _policies = null!;
    private IRepository<ChildPolicyVersion> _versions = null!;
    private IPolicyCommits _commits = null!;
    private RemovePolicyHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _policies = Substitute.For<IRepository<ChildPolicy>>();
        _versions = Substitute.For<IRepository<ChildPolicyVersion>>();
        _commits = Substitute.For<IPolicyCommits>();
        _versions.List(Arg.Any<ISpecification<ChildPolicyVersion>>(), Cancellation).Returns([]);
        _commits.Commit(Cancellation).Returns(new PolicyCommitted());
        _handler = new RemovePolicyHandler(_policies, _versions, _commits, new FakeLogger<RemovePolicyHandler>());
    }

    [Test]
    public async Task Handle_RemovesPolicyAndVersions_WhenChildHasPolicy()
    {
        // Arrange
        var (policy, version) = Stored();

        // Act
        await Handle();

        // Assert
        _policies.Received(1).Remove(policy);
        _versions.Received(1).Remove(version);
        await _commits.Received(1).Commit(Cancellation);
    }

    [Test]
    public async Task Handle_DoesNotCommit_WhenChildHasNothingStored()
    {
        // Act
        await Handle();

        // Assert
        await _commits.DidNotReceive().Commit(Cancellation);
    }

    [Test]
    public async Task Handle_RemovesAgain_WhenCommitConflicts()
    {
        // Arrange
        var (policy, _) = Stored();
        _commits.Commit(Cancellation).Returns(new PolicyChangedError(), new PolicyCommitted());

        // Act
        await Handle();

        // Assert
        _policies.Received(2).Remove(policy);
        await _commits.Received(2).Commit(Cancellation);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private (ChildPolicy Policy, ChildPolicyVersion Version) Stored()
    {
        var policy = ChildPolicy.Create(_event.FamilyId, _event.ChildId);
        var limits = DailyLimits.Create(60, 60, 60, 60, 60, 60, 60);
        var change = policy.Replace(limits, [], Guid.NewGuid(), DateTimeOffset.UtcNow);
        var version = change.Value.ShouldBeOfType<ChildPolicyVersion>();
        _policies.FirstOrDefault(Arg.Any<ISpecification<ChildPolicy>>(), Cancellation).Returns(policy);
        _versions.List(Arg.Any<ISpecification<ChildPolicyVersion>>(), Cancellation).Returns([version]);
        return (policy, version);
    }

    private Task Handle() => _handler.Handle(_event, Cancellation);
}
