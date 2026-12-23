using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Application.Pairing.CompensatePairings;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
    private CancellationTokenSource _cancellation = null!;
    private FakeTimeProvider _clock = null!;
    private FakeLogger<PairingCompensation> _logger = null!;
    private PairingCompensation _compensation = null!;
    private const int BatchSize = 200;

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
        _cancellation = new CancellationTokenSource();
        _clock = new FakeTimeProvider(_now);
        _logger = new FakeLogger<PairingCompensation>();
        _compensation = new PairingCompensation(_scopes, _reader, _clock, _logger);
    }

    [TearDown]
    public async Task TearDown()
    {
        _cancellation.Dispose();
        await _provider.DisposeAsync();
    }

    [Test]
    public async Task Run_AbandonsClaim_WhenWindowPassed()
    {
        // Arrange
        var pairing = Claimed(_now - PairingRequest.CompletionWindow);
        Rows(pairing);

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
        Rows(pairing);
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
        Rows(first, second);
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
        Rows(pairing);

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
        Rows(pairing);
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
        Rows(first, second);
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
        Rows(Lapsed(), Abandoned(), Abandoned());

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        _scopes.Received(3).CreateScope();
    }

    [Test]
    public async Task Run_ReleasesLaterRows_WhenFirstBatchFails()
    {
        // Arrange
        var rows = Many(BatchSize + 1, Abandoned);
        Rows(rows);
        var last = rows[^1];
        _identities.Deactivate(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Unavailable());
        _identities.Deactivate(last.DeviceId.ShouldNotBeNull(), Arg.Any<CancellationToken>()).Returns(Deactivated());

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        last.IdentityReleasedAt.ShouldBe(_now);
        await _identities.ReceivedWithAnyArgs(BatchSize + 1).Deactivate(default, default);
        FailedRows(result).ShouldBe(BatchSize);
    }

    [Test]
    public async Task Run_AbandonsNextClaim_WhenCommitThrows()
    {
        // Arrange
        var rows = Many(2, Lapsed);
        Rows(rows);
        var failure = new InvalidOperationException("Commit failed.");
        FirstCommitThrows(failure);

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        await _commits.Received(2).Commit(Arg.Any<CancellationToken>());
        rows[1].AbandonedAt.ShouldBe(_now);
        FailedRows(result).ShouldBe(1);
        AssertError(failure, rows[0].Id);
    }

    [Test]
    public async Task Run_ReleasesNextIdentity_WhenDeactivateThrows()
    {
        // Arrange
        var rows = Many(2, Abandoned);
        Rows(rows);
        var failure = new InvalidOperationException("Deactivate failed.");
        FirstDeactivateThrows(failure);

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        rows[0].IdentityReleasedAt.ShouldBeNull();
        rows[1].IdentityReleasedAt.ShouldBe(_now);
        FailedRows(result).ShouldBe(1);
        AssertError(failure, rows[0].Id);
    }

    [Test]
    public async Task Run_ReleasesIdentities_WhenAbandoningThrows()
    {
        // Arrange
        var abandoned = Abandoned();
        Rows(Lapsed(), abandoned);
        FirstCommitThrows(new InvalidOperationException("Commit failed."));

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        abandoned.IdentityReleasedAt.ShouldBe(_now);
        FailedRows(result).ShouldBe(1);
    }

    [Test]
    public async Task Run_ReturnsCompensated_WhenCommitConflicts()
    {
        // Arrange
        Rows(Lapsed(), Abandoned());
        _commits
            .Commit(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PairingCommitResult>(new PairingConflictError()));

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingsCompensated>();
    }

    [Test]
    public async Task Run_CountsFailure_WhenCallTimesOut()
    {
        // Arrange
        var rows = Many(2, Abandoned);
        Rows(rows);
        FirstDeactivateThrows(new TaskCanceledException("Timed out."));

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        rows[1].IdentityReleasedAt.ShouldBe(_now);
        FailedRows(result).ShouldBe(1);
    }

    [Test]
    public async Task Run_Throws_WhenCancelled()
    {
        // Arrange
        Rows(Many(2, Abandoned));
        _identities.Deactivate(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => CancelAndFail());

        // Act
        var run = () => _compensation.Run(_cancellation.Token);

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(run);
        await _identities.ReceivedWithAnyArgs(1).Deactivate(default, default);
    }

    [Test]
    public async Task Run_ReleasesIdentity_WhenPreviousRunFailed()
    {
        // Arrange
        var pairing = Abandoned();
        Rows(pairing);
        _identities.Deactivate(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Unavailable(), Deactivated());
        var failed = await _compensation.Run(Cancellation);

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        FailedRows(failed).ShouldBe(1);
        pairing.IdentityReleasedAt.ShouldBe(_now);
        result.Value.ShouldBeOfType<PairingsCompensated>();
    }

    [Test]
    public async Task Run_SkipsRow_WhenPairingCompletedMeanwhile()
    {
        // Arrange
        var listed = Lapsed();
        Rows(listed);
        var completed = Claimed(_now);
        completed.Complete(_now).Value.ShouldBeOfType<PairingRequest>();
        _pairings.GetById(listed.Id, Arg.Any<CancellationToken>()).Returns(completed);

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        await _commits.DidNotReceiveWithAnyArgs().Commit(default);
        result.Value.ShouldBeOfType<PairingsCompensated>();
    }

    [Test]
    public async Task Run_SkipsRow_WhenPairingIsGone()
    {
        // Arrange
        Rows(Lapsed(), Abandoned());
        _pairings.GetById(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PairingRequest?)null);

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        await _identities.DidNotReceiveWithAnyArgs().Deactivate(default, default);
        result.Value.ShouldBeOfType<PairingsCompensated>();
    }

    [Test]
    public async Task Run_Ends_WhenQueueHoldsExactlyOneBatch()
    {
        // Arrange
        var rows = Many(BatchSize, Abandoned);
        Rows(rows);

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        rows.ShouldAllBe(row => row.IdentityReleasedAt == _now);
        result.Value.ShouldBeOfType<PairingsCompensated>();
    }

    [Test]
    public async Task Run_Throws_WhenPageQueryFails()
    {
        // Arrange
        _reader
            .List(Arg.Any<ISpecification<PairingRequest, Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<Guid>>(new InvalidOperationException("Query failed.")));

        // Act
        var run = () => _compensation.Run(Cancellation);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(run);
    }

    [Test]
    public async Task Run_StopsStartingRows_WhenTimeLimitIsReached()
    {
        // Arrange
        Rows(Many(15, Abandoned));
        DeactivateTakesOneMinute(Unavailable());

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        await _identities.ReceivedWithAnyArgs(10).Deactivate(default, default);
        FailedRows(result).ShouldBe(10);
    }

    [Test]
    public async Task Run_ReturnsCompensated_WhenOnlyTimeLimitIsReached()
    {
        // Arrange
        var rows = Many(15, Abandoned);
        Rows(rows);
        DeactivateTakesOneMinute(Deactivated());

        // Act
        var result = await _compensation.Run(Cancellation);

        // Assert
        rows.Count(row => row.IdentityReleasedAt.HasValue).ShouldBe(10);
        result.Value.ShouldBeOfType<PairingsCompensated>();
    }

    [Test]
    public async Task Run_ContinuesWithRest_WhenPreviousRunStopped()
    {
        // Arrange
        var rows = Many(15, Abandoned);
        Rows(rows);
        DeactivateTakesOneMinute(Deactivated());
        await _compensation.Run(Cancellation);

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        rows.ShouldAllBe(row => row.IdentityReleasedAt.HasValue);
        await _identities.ReceivedWithAnyArgs(15).Deactivate(default, default);
    }

    [Test]
    public async Task Run_ReportsIdentityBacklog_WhenClaimsUseTimeLimit()
    {
        // Arrange
        Rows([.. Many(10, Lapsed), AbandonedAgo(TimeSpan.FromHours(2))]);
        CommitTakesOneMinute();

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        await _identities.DidNotReceiveWithAnyArgs().Deactivate(default, default);
        AssertBacklog("identities to release", "1", "02:00:00");
    }

    [Test]
    public async Task Run_ReportsClaimBacklog_WhenClaimsExceedTimeLimit()
    {
        // Arrange
        Rows(Many(15, Lapsed));
        CommitTakesOneMinute();

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        AssertBacklog("lapsed claims", "5", "00:10:00");
    }

    [Test]
    public async Task Run_LogsBacklog_WhenRowsRemain()
    {
        // Arrange
        Rows(AbandonedAgo(TimeSpan.FromHours(1)), AbandonedAgo(TimeSpan.FromHours(3)));
        _identities.Deactivate(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Unavailable());

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        AssertBacklog("identities to release", "2", "03:00:00");
    }

    [Test]
    public async Task Run_LogsNoBacklog_WhenQueueIsEmpty()
    {
        // Arrange
        Rows(Lapsed(), Abandoned());

        // Act
        await _compensation.Run(Cancellation);

        // Assert
        _logger.Collector.GetSnapshot().ShouldNotContain(entry => entry.Level == LogLevel.Warning);
    }

    // Evaluates each specification over the current state of the rows, so a second run sees what the first one changed.
    private void Rows(params PairingRequest[] rows)
    {
        _reader
            .List(Arg.Any<ISpecification<PairingRequest, Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Task.FromResult<IReadOnlyList<Guid>>([
                    .. call.Arg<ISpecification<PairingRequest, Guid>>().Evaluate(rows),
                ])
            );
        _reader
            .Count(Arg.Any<ISpecification<PairingRequest>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<ISpecification<PairingRequest>>().Evaluate(rows).Count());
        _reader
            .FirstOrDefault(Arg.Any<ISpecification<PairingRequest, DateTimeOffset?>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                call.Arg<ISpecification<PairingRequest, DateTimeOffset?>>().Evaluate(rows).FirstOrDefault()
            );
        foreach (var pairing in rows)
            _pairings.GetById(pairing.Id, Arg.Any<CancellationToken>()).Returns(pairing);
    }

    private void FirstCommitThrows(Exception exception) =>
        _commits
            .Commit(Arg.Any<CancellationToken>())
            .Returns(
                _ => Task.FromException<PairingCommitResult>(exception),
                _ => Task.FromResult<PairingCommitResult>(new PairingCommitted())
            );

    private void FirstDeactivateThrows(Exception exception) =>
        _identities
            .Deactivate(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                _ => Task.FromException<DeactivateDeviceIdentityResult>(exception),
                _ => Task.FromResult(Deactivated())
            );

    private void CommitTakesOneMinute() =>
        _commits
            .Commit(Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _clock.Advance(TimeSpan.FromMinutes(1));
                return Task.FromResult<PairingCommitResult>(new PairingCommitted());
            });

    private void DeactivateTakesOneMinute(DeactivateDeviceIdentityResult result) =>
        _identities
            .Deactivate(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _clock.Advance(TimeSpan.FromMinutes(1));
                return result;
            });

    private async Task<DeactivateDeviceIdentityResult> CancelAndFail()
    {
        await _cancellation.CancelAsync();
        throw new OperationCanceledException(_cancellation.Token);
    }

    private void AssertError(Exception exception, Guid pairingId)
    {
        var record = _logger.Collector.GetSnapshot().Single(entry => entry.Level == LogLevel.Error);
        record.Exception.ShouldBe(exception);
        record.GetStructuredStateValue("PairingId").ShouldBe(pairingId.ToString());
    }

    private void AssertBacklog(string queue, string count, string oldestAge)
    {
        var record = _logger
            .Collector.GetSnapshot()
            .Single(entry => entry.GetStructuredStateValue("PairingCount") is not null);
        record.Level.ShouldBe(LogLevel.Warning);
        record.GetStructuredStateValue("Queue").ShouldBe(queue);
        record.GetStructuredStateValue("PairingCount").ShouldBe(count);
        record.GetStructuredStateValue("OldestAge").ShouldBe(oldestAge);
    }

    private static int FailedRows(PairingCompensationResult result) =>
        result.Value.ShouldBeOfType<PairingCompensationError>().FailedRows;

    // Sorted by ID, the order the compensation handles them in.
    private static PairingRequest[] Many(int count, Func<PairingRequest> create) =>
        [.. Enumerable.Range(0, count).Select(_ => create()).OrderBy(pairing => pairing.Id)];

    private static PairingRequest Lapsed() => Claimed(_now - PairingRequest.CompletionWindow);

    private static PairingRequest Claimed(DateTimeOffset claimedAt)
    {
        var pairing = PairingRequest
            .Start(UserCode.From("BCDFGHJK"), "normalized key", "Windows 11", "1.2.3", claimedAt)
            .Value.ShouldBeOfType<PairingRequest>();
        pairing.Claim(Guid.NewGuid(), Guid.NewGuid(), "PC", Guid.NewGuid(), claimedAt);
        return pairing;
    }

    private static PairingRequest Abandoned() => AbandonedAgo(PairingRequest.CompletionWindow);

    private static PairingRequest AbandonedAgo(TimeSpan age)
    {
        var abandonedAt = _now - age;
        var pairing = Claimed(abandonedAt - TimeSpan.FromMinutes(20));
        pairing.Abandon(abandonedAt).Value.ShouldBeOfType<PairingRequest>();
        return pairing;
    }

    private static DeactivateDeviceIdentityResult Deactivated() => new DeviceIdentityDeactivated(Guid.Empty);

    private static DeactivateDeviceIdentityResult Unavailable() => new IdentityProviderUnavailableError();
}
