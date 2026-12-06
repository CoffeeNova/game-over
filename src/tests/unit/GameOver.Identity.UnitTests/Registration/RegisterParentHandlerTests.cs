using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Application.Registration.RegisterParent;

namespace GameOver.Identity.UnitTests.Registration;

public class RegisterParentHandlerTests
{
    private const string Email = "parent@example.com";
    private const string Password = "abcdefgh1";

    private IParentAccounts _accounts = null!;
    private RegisterParentHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _accounts = Substitute.For<IParentAccounts>();
        _handler = new RegisterParentHandler(_accounts);
    }

    [Test]
    public async Task Handle_CreatesAccount_WhenEmailIsNew()
    {
        // Arrange
        _accounts.Exists(Email, Arg.Any<CancellationToken>()).Returns(false);
        var command = new RegisterParentCommand(" Parent@Example.com ", Password);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<RegistrationAccepted>();
        await _accounts.Received(1).Create(Email, Password, Arg.Any<CancellationToken>());
        _accounts.DidNotReceive().HashAndDiscard(Arg.Any<string>());
    }

    [Test]
    public async Task Handle_HashesAndDoesNotCreate_WhenEmailExists()
    {
        // Arrange
        _accounts.Exists(Email, Arg.Any<CancellationToken>()).Returns(true);
        var command = new RegisterParentCommand(" Parent@Example.com ", Password);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<RegistrationAccepted>();
        _accounts.Received(1).HashAndDiscard(Password);
        await _accounts.DidNotReceive().Create(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ReturnsPasswordRejected_BeforeExistenceCheck_WhenPasswordViolatesPolicy()
    {
        // Arrange
        var command = new RegisterParentCommand(Email, "short");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<PasswordRejectedError>().Codes.ShouldContain("PasswordTooShort");
        await _accounts.DidNotReceive().Exists(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _accounts.DidNotReceive().Create(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        _accounts.DidNotReceive().HashAndDiscard(Arg.Any<string>());
    }
}
