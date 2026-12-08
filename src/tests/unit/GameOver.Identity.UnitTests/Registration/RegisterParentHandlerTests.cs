using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Application.Registration.RegisterParent;
using GameOver.Identity.Application.Verification;
using GameOver.Identity.Domain.Verification;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Identity.UnitTests.Registration;

public class RegisterParentHandlerTests
{
    private const string Email = "parent@example.com";
    private const string Password = "abcdefgh1";
    private const string PasswordHash = "hashed-password";

    private static readonly DateTimeOffset _now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid _userId = Guid.NewGuid();

    private IParentAccounts _accounts = null!;
    private IAccountLock _accountLock = null!;
    private IEmailLimits _limits = null!;
    private IRepository<PendingRegistration> _pending = null!;
    private IRepository<SentEmail> _sentEmails = null!;
    private List<PendingRegistration> _addedPending = null!;
    private List<SentEmail> _addedSentEmails = null!;
    private RegisterParentHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _accounts = Substitute.For<IParentAccounts>();
        _accounts.HashPassword(Password).Returns(PasswordHash);
        _accounts.CreateUnverified(Email, _now, Arg.Any<CancellationToken>()).Returns(_userId);
        _accountLock = Substitute.For<IAccountLock>();
        _limits = Substitute.For<IEmailLimits>();
        _limits.Allows(Arg.Any<Guid?>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        _addedPending = [];
        _addedSentEmails = [];
        _pending = Substitute.For<IRepository<PendingRegistration>>();
        _pending
            .When(repository => repository.Add(Arg.Any<PendingRegistration>()))
            .Do(call => _addedPending.Add(call.Arg<PendingRegistration>()));
        _sentEmails = Substitute.For<IRepository<SentEmail>>();
        _sentEmails
            .When(repository => repository.Add(Arg.Any<SentEmail>()))
            .Do(call => _addedSentEmails.Add(call.Arg<SentEmail>()));
        var time = new FakeTimeProvider(_now);
        _handler = new RegisterParentHandler(_accounts, _accountLock, _limits, _pending, _sentEmails, time);
    }

    [Test]
    public async Task Handle_CreatesAccountPendingRegistrationAndVerificationEmail_WhenEmailIsNew()
    {
        // Arrange
        _accounts.Find(Email, Arg.Any<CancellationToken>()).Returns((ParentAccount?)null);
        var command = new RegisterParentCommand(" Parent@Example.com ", Password, Locale.Match("pt")!);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<RegistrationAccepted>();
        await _accounts.Received(1).CreateUnverified(Email, _now, Arg.Any<CancellationToken>());
        var pending = _addedPending.ShouldHaveSingleItem();
        pending.UserId.ShouldBe(_userId);
        pending.PasswordHash.ShouldBe(PasswordHash);
        pending.Locale.ShouldBe("pt-BR");
        pending.CreatedAt.ShouldBe(_now);
        var sent = _addedSentEmails.ShouldHaveSingleItem();
        sent.UserId.ShouldBe(_userId);
        sent.Kind.ShouldBe(SentEmailKind.Verification);
        var requested = sent.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<VerificationEmailRequested>();
        requested.Email.ShouldBe(Email);
        requested.Locale.ShouldBe("pt-BR");
        VerificationToken.HashOf(requested.Token).ShouldBe(pending.TokenHash);
        await _limits.Received(1).Allows(null, _now, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_AddsPendingRegistration_WhenAccountIsUnverified()
    {
        // Arrange
        _accounts.Find(Email, Arg.Any<CancellationToken>()).Returns(new ParentAccount(_userId, Email, false, null));
        var command = new RegisterParentCommand(Email, Password, Locale.Default);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<RegistrationAccepted>();
        await _accounts
            .DidNotReceive()
            .CreateUnverified(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        _addedPending.ShouldHaveSingleItem().UserId.ShouldBe(_userId);
        _addedSentEmails
            .ShouldHaveSingleItem()
            .DomainEvents.ShouldHaveSingleItem()
            .ShouldBeOfType<VerificationEmailRequested>();
        await _limits.Received(1).Allows(_userId, _now, Arg.Any<CancellationToken>());
    }

    [TestCase("it-IT", "it-IT")]
    [TestCase(null, "en-US")]
    public async Task Handle_RaisesAccountExistsNoticeInStoredLocale_WhenAccountIsVerified(
        string? stored,
        string expected
    )
    {
        // Arrange
        _accounts.Find(Email, Arg.Any<CancellationToken>()).Returns(new ParentAccount(_userId, Email, true, stored));
        var command = new RegisterParentCommand(Email, Password, Locale.Match("fr")!);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<RegistrationAccepted>();
        _addedPending.ShouldBeEmpty();
        var sent = _addedSentEmails.ShouldHaveSingleItem();
        sent.Kind.ShouldBe(SentEmailKind.AccountExists);
        sent.DomainEvents.ShouldHaveSingleItem().ShouldBe(new AccountExistsNoticeRequested(Email, expected));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_StoresNothing_WhenLimitBlocks(bool accountExists)
    {
        // Arrange
        ParentAccount? account = accountExists ? new ParentAccount(_userId, Email, false, null) : null;
        _accounts.Find(Email, Arg.Any<CancellationToken>()).Returns(account);
        _limits.Allows(Arg.Any<Guid?>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(false);
        var command = new RegisterParentCommand(Email, Password, Locale.Default);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<RegistrationAccepted>();
        _accounts.Received(1).HashPassword(Password);
        await _accounts
            .DidNotReceive()
            .CreateUnverified(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        _addedPending.ShouldBeEmpty();
        _addedSentEmails.ShouldBeEmpty();
    }

    [TestCase(null, false)]
    [TestCase("unverified", false)]
    [TestCase("verified", false)]
    [TestCase(null, true)]
    public async Task Handle_HashesExactlyOnce_OnEveryPath(string? account, bool limitBlocks)
    {
        // Arrange
        _accounts
            .Find(Email, Arg.Any<CancellationToken>())
            .Returns(account is null ? null : new ParentAccount(_userId, Email, account == "verified", null));
        _limits.Allows(Arg.Any<Guid?>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(!limitBlocks);
        var command = new RegisterParentCommand(Email, Password, Locale.Default);

        // Act
        await _handler.Handle(command, CancellationToken.None);

        // Assert
        _accounts.Received(1).HashPassword(Arg.Any<string>());
    }

    [Test]
    public async Task Handle_ReturnsPasswordRejected_BeforeLocking()
    {
        // Arrange
        var command = new RegisterParentCommand(Email, "short", Locale.Default);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<PasswordRejectedError>().Codes.ShouldContain("PasswordTooShort");
        await _accountLock.DidNotReceive().Acquire(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _accounts.DidNotReceive().Find(Arg.Any<string>(), Arg.Any<CancellationToken>());
        _accounts.DidNotReceive().HashPassword(Arg.Any<string>());
        _addedPending.ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_LocksOnNormalizedEmail_BeforeLookingUpTheAccount()
    {
        // Arrange
        _accounts.Find(Email, Arg.Any<CancellationToken>()).Returns((ParentAccount?)null);
        var command = new RegisterParentCommand(" Parent@Example.com ", Password, Locale.Default);

        // Act
        await _handler.Handle(command, CancellationToken.None);

        // Assert
        Received.InOrder(() =>
        {
            _accounts.HashPassword(Password);
            _accountLock.Acquire(Email, Arg.Any<CancellationToken>());
            _accounts.Find(Email, Arg.Any<CancellationToken>());
        });
    }
}
