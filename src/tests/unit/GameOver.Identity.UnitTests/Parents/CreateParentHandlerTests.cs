using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Application.Parents.CreateParent;
using GameOver.Identity.Domain.Parents;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Identity.UnitTests.Parents;

public sealed class CreateParentHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
    private readonly ProviderAccount _account = new("https://issuer.test", Guid.NewGuid().ToString());
    private List<Parent> _added = null!;
    private IParentLock _lock = null!;
    private IRepository<Parent> _parents = null!;
    private FakeLogger<CreateParentHandler> _logger = null!;
    private CreateParentHandler _handler = null!;

    private const string Email = "parent@example.com";

    [SetUp]
    public void SetUp()
    {
        _added = [];
        _lock = Substitute.For<IParentLock>();
        _parents = Substitute.For<IRepository<Parent>>();
        _parents.When(parents => parents.Add(Arg.Any<Parent>())).Do(call => _added.Add(call.Arg<Parent>()));
        _logger = new FakeLogger<CreateParentHandler>();
        _handler = new CreateParentHandler(_lock, _parents, new FakeTimeProvider(_now), _logger);
    }

    [Test]
    public async Task Handle_ReturnsExisting_WhenParentExists()
    {
        // Arrange
        var existing = Existing(Email);

        // Act
        var result = await _handler.Handle(new CreateParentCommand(_account, Email, null), CancellationToken.None);

        // Assert
        result.ParentId.ShouldBe(existing.Id);
        result.Created.ShouldBeFalse();
        _added.ShouldBeEmpty();
        _logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_AddsParentWithAccountEmailAndTime_WhenNoParent()
    {
        // Arrange
        Existing(null, exists: false);

        // Act
        var result = await _handler.Handle(new CreateParentCommand(_account, Email, null), CancellationToken.None);

        // Assert
        result.Created.ShouldBeTrue();
        var parent = _added.ShouldHaveSingleItem();
        result.ParentId.ShouldBe(parent.Id);
        parent.Issuer.ShouldBe(_account.Issuer);
        parent.Subject.ShouldBe(_account.Subject);
        parent.Email.ShouldBe(Email);
        parent.CreatedAt.ShouldBe(_now);
    }

    [Test]
    public async Task Handle_UpdatesEmail_WhenVerifiedEmailChanged()
    {
        // Arrange
        var existing = Existing("old@example.com");

        // Act
        await _handler.Handle(new CreateParentCommand(_account, Email, null), CancellationToken.None);

        // Assert
        existing.Email.ShouldBe(Email);
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldBe($"Parent {existing.Id} email updated.");
    }

    [Test]
    public async Task Handle_KeepsEmail_WhenNoVerifiedEmail()
    {
        // Arrange
        var existing = Existing(Email);

        // Act
        await _handler.Handle(new CreateParentCommand(_account, null, null), CancellationToken.None);

        // Assert
        existing.Email.ShouldBe(Email);
    }

    [Test]
    public async Task Handle_LocksBeforeFinding_WhenCommandIsHandled()
    {
        // Arrange
        var command = new CreateParentCommand(_account, Email, null);

        // Act
        await _handler.Handle(command, CancellationToken.None);

        // Assert
        Received.InOrder(() =>
        {
            _lock.Acquire(_account, Arg.Any<CancellationToken>());
            _parents.FirstOrDefault(Arg.Any<ISpecification<Parent>>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task Handle_LogsParentIdOnly_WhenCreated()
    {
        // Arrange
        Existing(null, exists: false);

        // Act
        var result = await _handler.Handle(new CreateParentCommand(_account, Email, null), CancellationToken.None);

        // Assert
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldBe($"Creating parent {result.ParentId}.");
    }

    [Test]
    public async Task Handle_AddsParentWithLogin_WhenNoParent()
    {
        // Arrange
        Existing(null, exists: false);

        // Act
        await _handler.Handle(new CreateParentCommand(_account, Email, "Pat"), CancellationToken.None);

        // Assert
        _added.ShouldHaveSingleItem().Login.ShouldBe("Pat");
    }

    [Test]
    public async Task Handle_UpdatesLoginAndLogsParentIdOnly_WhenLoginChanged()
    {
        // Arrange
        var existing = Existing(Email);

        // Act
        await _handler.Handle(new CreateParentCommand(_account, Email, "Pat"), CancellationToken.None);

        // Assert
        existing.Login.ShouldBe("Pat");
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldBe($"Parent {existing.Id} login updated.");
    }

    [Test]
    public void ToString_OmitsEmailAndLogin_WhenBothAreSet()
    {
        // Arrange
        var command = new CreateParentCommand(_account, Email, "Pat");

        // Act
        var text = command.ToString();

        // Assert
        text.ShouldBe("CreateParentCommand");
    }

    private Parent Existing(string? email, bool exists = true)
    {
        var parent = Parent.Create(_account.Issuer, _account.Subject, email, null, _now);
        _parents
            .FirstOrDefault(Arg.Any<ISpecification<Parent>>(), Arg.Any<CancellationToken>())
            .Returns(exists ? parent : null);
        return parent;
    }
}
