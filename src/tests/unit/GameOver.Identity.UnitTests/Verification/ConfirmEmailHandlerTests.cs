using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Application.Verification.ConfirmEmail;
using GameOver.Identity.Domain.Verification;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Identity.UnitTests.Verification;

public class ConfirmEmailHandlerTests
{
    private const string Email = "parent@example.com";
    private const string Token = "the-token-value";

    private static readonly DateTimeOffset _now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid _userId = Guid.NewGuid();

    private readonly List<PendingRegistration> _stored = [];
    private readonly List<PendingRegistration> _removed = [];
    private IParentAccounts _accounts = null!;
    private IAccountLock _accountLock = null!;
    private IRepository<PendingRegistration> _pending = null!;
    private FakeTimeProvider _time = null!;
    private FakeLogger<ConfirmEmailHandler> _logger = null!;
    private ConfirmEmailHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _stored.Clear();
        _removed.Clear();
        _accounts = Substitute.For<IParentAccounts>();
        _accounts
            .FindById(_userId, Arg.Any<CancellationToken>())
            .Returns(new ParentAccount(_userId, Email, false, null));
        _accountLock = Substitute.For<IAccountLock>();
        _time = new FakeTimeProvider(_now);
        _pending = TrackedRepository();
        _logger = new FakeLogger<ConfirmEmailHandler>();
        _handler = new ConfirmEmailHandler(ReadRepository(), _pending, _accounts, _accountLock, _time, _logger);
    }

    [Test]
    public async Task Handle_ActivatesPasswordOfThisRegistration()
    {
        // Arrange
        Store("other-password-hash", "fr-FR", "other-token");
        Store("own-password-hash", "pt-BR", Token);

        // Act
        var result = await _handler.Handle(new ConfirmEmailCommand(Token), CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<EmailConfirmed>();
        await _accounts.Received(1).Activate(_userId, "own-password-hash", "pt-BR", Arg.Any<CancellationToken>());
        await _accountLock.Received(1).Acquire(Email, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_RemovesAllPendingRegistrations()
    {
        // Arrange
        var others = new[] { Store("hash-a", "en-US", "token-a"), Store("hash-b", "en-US", "token-b") };
        var own = Store("hash-c", "en-US", Token);
        var ofAnotherAccount = Store("hash-d", "en-US", "token-d", Guid.NewGuid());

        // Act
        await _handler.Handle(new ConfirmEmailCommand(Token), CancellationToken.None);

        // Assert
        _removed.ShouldBe([.. others, own], ignoreOrder: true);
        _removed.ShouldNotContain(ofAnotherAccount);
    }

    [Test]
    public async Task Handle_ReturnsInvalid_WhenTokenUnknown()
    {
        // Arrange
        Store("hash", "en-US", "another-token");

        // Act
        var result = await _handler.Handle(new ConfirmEmailCommand(Token), CancellationToken.None);

        // Assert
        AssertNothingChanged(result, VerificationLinkProblem.UnknownToken);
        await _accountLock.DidNotReceive().Acquire(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task Handle_ReturnsInvalid_WhenTokenIsEmpty(string token)
    {
        // Arrange
        Store("hash", "en-US", Token);

        // Act
        var result = await _handler.Handle(new ConfirmEmailCommand(token), CancellationToken.None);

        // Assert
        AssertNothingChanged(result, VerificationLinkProblem.MissingToken);
    }

    [Test]
    public async Task Handle_ReturnsInvalid_WhenExpired()
    {
        // Arrange
        Store("hash", "en-US", Token);
        _time.Advance(PendingRegistration.LinkLifetime);

        // Act
        var result = await _handler.Handle(new ConfirmEmailCommand(Token), CancellationToken.None);

        // Assert
        AssertNothingChanged(result, VerificationLinkProblem.Expired);
    }

    [Test]
    public async Task Handle_ReturnsInvalid_WhenAccountAlreadyConfirmed()
    {
        // Arrange
        Store("hash", "en-US", Token);
        _accounts
            .FindById(_userId, Arg.Any<CancellationToken>())
            .Returns(new ParentAccount(_userId, Email, true, null));

        // Act
        var result = await _handler.Handle(new ConfirmEmailCommand(Token), CancellationToken.None);

        // Assert
        AssertNothingChanged(result, VerificationLinkProblem.AlreadyVerified);
    }

    [Test]
    public async Task Handle_ReturnsInvalid_WhenAccountIsMissing()
    {
        // Arrange
        Store("hash", "en-US", Token);
        _accounts.FindById(_userId, Arg.Any<CancellationToken>()).Returns((ParentAccount?)null);

        // Act
        var result = await _handler.Handle(new ConfirmEmailCommand(Token), CancellationToken.None);

        // Assert
        AssertNothingChanged(result, VerificationLinkProblem.AccountNotFound);
    }

    [Test]
    public async Task Handle_ReturnsInvalid_WhenRegistrationVanishesUnderLock()
    {
        // Arrange
        Store("hash", "en-US", Token);
        _accountLock
            .When(accountLock => accountLock.Acquire(Email, Arg.Any<CancellationToken>()))
            .Do(_ => _stored.Clear());

        // Act
        var result = await _handler.Handle(new ConfirmEmailCommand(Token), CancellationToken.None);

        // Assert
        AssertNothingChanged(result, VerificationLinkProblem.UnknownToken);
        await _accountLock.Received(1).Acquire(Email, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ReturnsInvalid_WhenRegistrationExpiresWhileWaitingForLock()
    {
        // Arrange
        Store("hash", "en-US", Token);
        _accountLock
            .When(accountLock => accountLock.Acquire(Email, Arg.Any<CancellationToken>()))
            .Do(_ => _time.Advance(PendingRegistration.LinkLifetime));

        // Act
        var result = await _handler.Handle(new ConfirmEmailCommand(Token), CancellationToken.None);

        // Assert
        AssertNothingChanged(result, VerificationLinkProblem.Expired);
    }

    [Test]
    public async Task Handle_LogsProblemWithoutToken_WhenLinkIsInvalid()
    {
        // Arrange
        Store("hash", "en-US", Token);
        _time.Advance(PendingRegistration.LinkLifetime);

        // Act
        await _handler.Handle(new ConfirmEmailCommand(Token), CancellationToken.None);

        // Assert
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Information);
        record.Message.ShouldBe("Verification link rejected: Expired.");
    }

    [Test]
    public async Task Handle_TrimsToken()
    {
        // Arrange
        Store("hash", "it-IT", Token);

        // Act
        var result = await _handler.Handle(new ConfirmEmailCommand($"  {Token}\r\n"), CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<EmailConfirmed>();
        await _accounts.Received(1).Activate(_userId, "hash", "it-IT", Arg.Any<CancellationToken>());
    }

    [Test]
    public void ToString_HidesToken()
    {
        // Act
        var text = new ConfirmEmailCommand(Token).ToString();

        // Assert
        text.ShouldBe(nameof(ConfirmEmailCommand));
    }

    private void AssertNothingChanged(ConfirmEmailResult result, VerificationLinkProblem expectedProblem)
    {
        result.Value.ShouldBeOfType<VerificationLinkInvalidError>().Problem.ShouldBe(expectedProblem);
        _accounts
            .DidNotReceive()
            .Activate(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        _removed.ShouldBeEmpty();
    }

    private PendingRegistration Store(string passwordHash, string locale, string token, Guid? userId = null)
    {
        var registration = PendingRegistration.Start(
            userId ?? _userId,
            passwordHash,
            locale,
            VerificationToken.HashOf(token),
            _now
        );
        _stored.Add(registration);
        return registration;
    }

    private IReadRepository<PendingRegistration> ReadRepository()
    {
        var repository = Substitute.For<IReadRepository<PendingRegistration>>();
        repository
            .FirstOrDefault(Arg.Any<ISpecification<PendingRegistration>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Task.FromResult(call.Arg<ISpecification<PendingRegistration>>().Evaluate(_stored).FirstOrDefault())
            );
        return repository;
    }

    private IRepository<PendingRegistration> TrackedRepository()
    {
        var repository = Substitute.For<IRepository<PendingRegistration>>();
        repository
            .FirstOrDefault(Arg.Any<ISpecification<PendingRegistration>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Task.FromResult(call.Arg<ISpecification<PendingRegistration>>().Evaluate(_stored).FirstOrDefault())
            );
        repository
            .List(Arg.Any<ISpecification<PendingRegistration>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Task.FromResult<IReadOnlyList<PendingRegistration>>([
                    .. call.Arg<ISpecification<PendingRegistration>>().Evaluate(_stored),
                ])
            );
        repository
            .When(tracked => tracked.Remove(Arg.Any<PendingRegistration>()))
            .Do(call => _removed.Add(call.Arg<PendingRegistration>()));
        return repository;
    }
}
