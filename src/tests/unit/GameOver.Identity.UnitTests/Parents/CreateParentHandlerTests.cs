using GameOver.Identity.Application.Parents;
using GameOver.Identity.Application.Parents.CreateParent;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Identity.UnitTests.Parents;

public sealed class CreateParentHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
    private readonly ProviderAccount _account = new("https://issuer.test", Guid.NewGuid().ToString());
    private readonly Guid _id = Guid.NewGuid();
    private IParentLogins _logins = null!;
    private FakeLogger<CreateParentHandler> _logger = null!;
    private CreateParentHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _logins = Substitute.For<IParentLogins>();
        _logins.Add(_account, _now).Returns(_id);
        _logger = new FakeLogger<CreateParentHandler>();
        _handler = new CreateParentHandler(_logins, new FakeTimeProvider(_now), _logger);
    }

    [Test]
    public async Task Handle_ReturnsExisting_WhenLoginExists()
    {
        // Arrange
        _logins.FindParentId(_account, Arg.Any<CancellationToken>()).Returns(_id);

        // Act
        var result = await _handler.Handle(new CreateParentCommand(_account), CancellationToken.None);

        // Assert
        result.ParentId.ShouldBe(_id);
        result.Created.ShouldBeFalse();
        _logins.DidNotReceive().Add(Arg.Any<ProviderAccount>(), Arg.Any<DateTimeOffset>());
        _logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_AddsAndReturnsCreated_WhenNoLogin()
    {
        // Arrange
        _logins.FindParentId(_account, Arg.Any<CancellationToken>()).Returns((Guid?)null);

        // Act
        var result = await _handler.Handle(new CreateParentCommand(_account), CancellationToken.None);

        // Assert
        result.ParentId.ShouldBe(_id);
        result.Created.ShouldBeTrue();
        _logins.Received(1).Add(_account, _now);
    }

    [Test]
    public async Task Handle_LocksBeforeFinding()
    {
        // Arrange
        var command = new CreateParentCommand(_account);

        // Act
        await _handler.Handle(command, CancellationToken.None);

        // Assert
        Received.InOrder(() =>
        {
            _logins.Lock(_account, Arg.Any<CancellationToken>());
            _logins.FindParentId(_account, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task Handle_LogsParentIdOnly_WhenCreated()
    {
        // Arrange
        _logins.FindParentId(_account, Arg.Any<CancellationToken>()).Returns((Guid?)null);

        // Act
        await _handler.Handle(new CreateParentCommand(_account), CancellationToken.None);

        // Assert
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldContain(_id.ToString());
        record.Message.ShouldNotContain(_account.Subject);
        record.Message.ShouldNotContain(_account.Issuer);
    }
}
