using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Application.Pairing.CompensatePairings;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Devices.UnitTests.Pairing;

public sealed class PairingCompensationTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private IReadRepository<PairingRequest> _reader = null!;
    private IRepository<PairingRequest> _pairings = null!;
    private IPairingCommits _commits = null!;
    private IDeviceIdentities _identities = null!;
    private IServiceScopeFactory _scopes = null!;
    private ServiceProvider _provider = null!;
    private PairingCompensation _compensation = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [SetUp]
    public void SetUp()
    {
        _reader = Substitute.For<IReadRepository<PairingRequest>>();
        _pairings = Substitute.For<IRepository<PairingRequest>>();
        _commits = Substitute.For<IPairingCommits>();
        _commits
            .Commit(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PairingCommitResult>(new PairingCommitted()));
        _identities = Substitute.For<IDeviceIdentities>();
        _identities.Deactivate(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Deactivated());
        _provider = new ServiceCollection()
            .AddSingleton(_pairings)
            .AddSingleton(_commits)
            .AddSingleton(_identities)
            .BuildServiceProvider();
        _scopes = Substitute.For<IServiceScopeFactory>();
        _scopes.CreateScope().Returns(_ => _provider.CreateScope());
        _compensation = new PairingCompensation(
            _scopes,
            _reader,
            new FakeTimeProvider(_now),
            new FakeLogger<PairingCompensation>()
        );
    }

    [TearDown]
    public async Task TearDown() => await _provider.DisposeAsync();

    [Test]
    public async Task Run_AbandonsClaim_WhenWindowPassed()
    {
        // Arrange
        var pairing = Claimed(_now - PairingRequest.CompletionWindow);
        Rows(lapsed: [pairing], abandoned: []);

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        pairing.AbandonedAt.ShouldBe(_now);
        await _commits.Received(1).Commit(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Run_SkipsRow_WhenAbandonCommitConflicts()
    {
        // Arrange
        var pairing = Claimed(_now - PairingRequest.CompletionWindow);
        Rows(lapsed: [pairing], abandoned: []);
        _commits
            .Commit(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PairingCommitResult>(new PairingConflictError()));

        // Act
        var run = () => _compensation.Run(Cancellation);

        // Assert
        await Should.NotThrowAsync(run);
        await _identities.DidNotReceiveWithAnyArgs().Deactivate(default, default);
    }

    [Test]
    public async Task Run_ContinuesWithNextRow_WhenAbandonCommitConflicts()
    {
        // Arrange
        var first = Claimed(_now - PairingRequest.CompletionWindow);
        var second = Claimed(_now - PairingRequest.CompletionWindow);
        Rows(lapsed: [first, second], abandoned: []);
        _commits
            .Commit(Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult<PairingCommitResult>(new PairingConflictError()),
                Task.FromResult<PairingCommitResult>(new PairingCommitted())
            );

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        second.AbandonedAt.ShouldBe(_now);
        await _commits.Received(2).Commit(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Run_ReleasesIdentity_WhenDeactivated()
    {
        // Arrange
        var pairing = Abandoned();
        Rows(lapsed: [], abandoned: [pairing]);

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        pairing.IdentityReleasedAt.ShouldBe(_now);
        await _identities.Received(1).Deactivate(pairing.DeviceId.ShouldNotBeNull(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Run_ReleasesIdentity_WhenIdentityIsNotFound()
    {
        // Arrange
        var pairing = Abandoned();
        Rows(lapsed: [], abandoned: [pairing]);
        _identities
            .Deactivate(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new DeactivateDeviceIdentityResult(new NotFoundError()));

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        pairing.IdentityReleasedAt.ShouldBe(_now);
    }

    [Test]
    public async Task Run_KeepsRowAndContinues_WhenProviderUnavailable()
    {
        // Arrange
        var first = Abandoned();
        var second = Abandoned();
        Rows(lapsed: [], abandoned: [first, second]);
        _identities
            .Deactivate(first.DeviceId.ShouldNotBeNull(), Arg.Any<CancellationToken>())
            .Returns(new DeactivateDeviceIdentityResult(new IdentityProviderUnavailableError()));

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        first.IdentityReleasedAt.ShouldBeNull();
        second.IdentityReleasedAt.ShouldBe(_now);
    }

    [Test]
    public async Task Run_UsesOneScopePerRow_WhenProcessingRows()
    {
        // Arrange
        Rows(lapsed: [Claimed(_now - PairingRequest.CompletionWindow)], abandoned: [Abandoned(), Abandoned()]);

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        _scopes.Received(3).CreateScope();
    }

    private void Rows(PairingRequest[] lapsed, PairingRequest[] abandoned)
    {
        _reader
            .List(Arg.Any<ISpecification<PairingRequest, Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var rows = call.Arg<ISpecification<PairingRequest, Guid>>() is LapsedClaimsAt ? lapsed : abandoned;
                return Task.FromResult<IReadOnlyList<Guid>>([.. rows.Select(row => row.Id)]);
            });
        foreach (var pairing in lapsed.Concat(abandoned))
            _pairings.GetById(pairing.Id, Arg.Any<CancellationToken>()).Returns(pairing);
    }

    private static PairingRequest Claimed(DateTimeOffset claimedAt)
    {
        var pairing = PairingRequest
            .Start(UserCode.From("BCDFGHJK"), "normalized key", "Windows 11", "1.2.3", claimedAt)
            .Value.ShouldBeOfType<PairingRequest>();
        pairing.Claim(Guid.NewGuid(), Guid.NewGuid(), "PC", Guid.NewGuid(), claimedAt);
        return pairing;
    }

    private static PairingRequest Abandoned()
    {
        var claimedAt = _now - TimeSpan.FromMinutes(30);
        var pairing = Claimed(claimedAt);
        pairing.Abandon(_now - PairingRequest.CompletionWindow).Value.ShouldBeOfType<PairingRequest>();
        return pairing;
    }

    private static DeactivateDeviceIdentityResult Deactivated() => new DeviceIdentityDeactivated(Guid.Empty);
}
