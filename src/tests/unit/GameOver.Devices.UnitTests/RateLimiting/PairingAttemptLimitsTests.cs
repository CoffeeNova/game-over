using System.Threading.RateLimiting;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.Devices.Api.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Devices.UnitTests.RateLimiting;

public sealed class PairingAttemptLimitsTests
{
    private FakeLogger<PairingAttemptLimits> _logger = null!;

    [SetUp]
    public void SetUp() => _logger = new FakeLogger<PairingAttemptLimits>();

    [Test]
    public void Admit_Refuses_WhenParentUsedItsFailures()
    {
        // Arrange
        using var limits = new PairingAttemptLimits(_logger, parentFailureLimit: 2, globalFailureLimit: 9);
        var parent = Guid.NewGuid();
        limits.RecordFailure(parent);
        limits.RecordFailure(parent);

        // Act
        using var refused = limits.Admit(parent);
        using var other = limits.Admit(Guid.NewGuid());

        // Assert
        refused.IsAcquired.ShouldBeFalse();
        refused.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter).ShouldBeTrue();
        retryAfter.ShouldBeGreaterThan(TimeSpan.Zero);
        other.IsAcquired.ShouldBeTrue();
    }

    [Test]
    public void Admit_Refuses_WhenGlobalUsedItsFailures()
    {
        // Arrange
        using var limits = new PairingAttemptLimits(_logger, parentFailureLimit: 2, globalFailureLimit: 9);
        for (var parent = 0; parent < 4; parent++)
        {
            var id = Guid.NewGuid();
            limits.RecordFailure(id);
            limits.RecordFailure(id);
        }

        limits.RecordFailure(Guid.NewGuid());

        // Act
        using var refused = limits.Admit(Guid.NewGuid());

        // Assert
        refused.IsAcquired.ShouldBeFalse();
    }

    [Test]
    public void RecordFailure_LogsWarning_WhenGlobalLimitReached()
    {
        // Arrange
        using var limits = new PairingAttemptLimits(_logger, parentFailureLimit: 20, globalFailureLimit: 9);

        // Act
        for (var failure = 0; failure < 9; failure++)
            limits.RecordFailure(Guid.NewGuid());

        // Assert
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(Microsoft.Extensions.Logging.LogLevel.Warning);
        record.Message.ShouldBe("Pairing attempt global limit of 9 failed attempts reached.");
    }

    [Test]
    public void Admit_DoesNotConsumePermits_WhenAdmitted()
    {
        // Arrange
        using var limits = new PairingAttemptLimits(_logger, parentFailureLimit: 2, globalFailureLimit: 9);
        var parent = Guid.NewGuid();
        for (var request = 0; request < 50; request++)
            limits.Admit(parent).Dispose();

        // Act
        limits.RecordFailure(parent);
        using var stillAdmitted = limits.Admit(parent);
        limits.RecordFailure(parent);
        using var refused = limits.Admit(parent);

        // Assert
        stillAdmitted.IsAcquired.ShouldBeTrue();
        refused.IsAcquired.ShouldBeFalse();
    }

    [Test]
    public void Enter_Refuses_WhenParentHasRequestInFlight()
    {
        // Arrange
        using var limits = new PairingAttemptLimits(_logger, parentFailureLimit: 2, globalFailureLimit: 9);
        var parent = Guid.NewGuid();
        var first = limits.Enter(parent);

        // Act
        using var second = limits.Enter(parent);
        using var otherParent = limits.Enter(Guid.NewGuid());
        first.Dispose();
        using var afterRelease = limits.Enter(parent);

        // Assert
        second.IsAcquired.ShouldBeFalse();
        otherParent.IsAcquired.ShouldBeTrue();
        afterRelease.IsAcquired.ShouldBeTrue();
    }

    [Test]
    public async Task Limit_ReleasesConcurrencyLease_WhenEndpointThrows()
    {
        // Arrange
        using var limits = new PairingAttemptLimits(_logger, parentFailureLimit: 2, globalFailureLimit: 9);
        var parent = Guid.NewGuid();
        var caller = Substitute.For<ICallerContext>();
        caller.Caller.Returns(new ParentCaller(parent));
        await using var services = new ServiceCollection()
            .AddSingleton<IPairingAttemptLimits>(limits)
            .AddSingleton(caller)
            .BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var invocation = EndpointFilterInvocationContext.Create(context);

        // Act
        var failing = () =>
            PairingAttemptFilter.Limit(invocation, _ => throw new InvalidOperationException("boom")).AsTask();
        await Should.ThrowAsync<InvalidOperationException>(failing);

        // Assert
        using var next = limits.Enter(parent);
        next.IsAcquired.ShouldBeTrue();
    }
}
