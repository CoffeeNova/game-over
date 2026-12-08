using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Identity.Application.Verification;
using GameOver.Identity.Domain.Verification;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.UnitTests.Verification;

public class EmailLimitsTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid _userId = Guid.NewGuid();

    private readonly List<SentEmail> _log = [];
    private EmailVerificationOptions _options = null!;
    private EmailLimits _limits = null!;

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _options = new EmailVerificationOptions { PublicBaseUrl = new Uri("https://example.test") };
        var repository = Substitute.For<IReadRepository<SentEmail>>();
        repository
            .Count(Arg.Any<ISpecification<SentEmail>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(call.Arg<ISpecification<SentEmail>>().Evaluate(_log).Count()));
        _limits = new EmailLimits(repository, Options.Create(_options), NullLogger<EmailLimits>.Instance);
    }

    [Test]
    public async Task Allows_IsFalse_WhenThreeEmailsInLastTenMinutes()
    {
        // Arrange
        AddEmails(_userId, 3, _now - TimeSpan.FromMinutes(9));

        // Act
        var allowed = await _limits.Allows(_userId, _now, CancellationToken.None);

        // Assert
        allowed.ShouldBeFalse();
    }

    [Test]
    public async Task Allows_IsTrue_WhenOldestIsExactlyTenMinutesOld()
    {
        // Arrange
        AddEmails(_userId, 1, _now - TimeSpan.FromMinutes(10));
        AddEmails(_userId, 2, _now - TimeSpan.FromMinutes(5));

        // Act
        var allowed = await _limits.Allows(_userId, _now, CancellationToken.None);

        // Assert
        allowed.ShouldBeTrue();
    }

    [Test]
    public async Task Allows_IsFalse_WhenConfiguredPerAccountCapReachedInConfiguredWindow()
    {
        // Arrange
        _options.PerAccountCap = 1;
        _options.PerAccountWindow = TimeSpan.FromHours(1);
        AddEmails(_userId, 1, _now - TimeSpan.FromMinutes(30));

        // Act
        var allowed = await _limits.Allows(_userId, _now, CancellationToken.None);

        // Assert
        allowed.ShouldBeFalse();
    }

    [Test]
    public async Task Allows_IsTrue_WhenOtherAccountsReachedTheirLimit()
    {
        // Arrange
        AddEmails(Guid.NewGuid(), 3, _now);

        // Act
        var allowed = await _limits.Allows(_userId, _now, CancellationToken.None);

        // Assert
        allowed.ShouldBeTrue();
    }

    [Test]
    public async Task Allows_IsFalse_WhenGlobalHourlyCapReached()
    {
        // Arrange
        _options.GlobalHourlyCap = 5;
        AddEmails(Guid.NewGuid(), 5, _now - TimeSpan.FromMinutes(59));

        // Act
        var allowed = await _limits.Allows(null, _now, CancellationToken.None);

        // Assert
        allowed.ShouldBeFalse();
    }

    [Test]
    public async Task Allows_IsTrue_WhenHourlyCapEmailsAreOlderThanAnHour()
    {
        // Arrange
        _options.GlobalHourlyCap = 5;
        AddEmails(Guid.NewGuid(), 5, _now - TimeSpan.FromHours(1));

        // Act
        var allowed = await _limits.Allows(null, _now, CancellationToken.None);

        // Assert
        allowed.ShouldBeTrue();
    }

    [Test]
    public async Task Allows_IsFalse_WhenGlobalDailyCapReached()
    {
        // Arrange
        _options.GlobalDailyCap = 4;
        AddEmails(Guid.NewGuid(), 4, _now - TimeSpan.FromHours(23));

        // Act
        var allowed = await _limits.Allows(null, _now, CancellationToken.None);

        // Assert
        allowed.ShouldBeFalse();
    }

    [Test]
    public async Task Allows_IsFalse_WhenGlobalCapIsZero()
    {
        // Arrange
        _options.GlobalHourlyCap = 0;

        // Act
        var allowed = await _limits.Allows(null, _now, CancellationToken.None);

        // Assert
        allowed.ShouldBeFalse();
    }

    private void AddEmails(Guid userId, int count, DateTimeOffset sentAt)
    {
        for (var index = 0; index < count; index++)
            _log.Add(SentEmail.AccountExists(userId, "x@example.com", Locale.Default.Tag, sentAt));
    }
}
