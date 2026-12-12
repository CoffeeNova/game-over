using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Application.Parents.IdentifyParent;
using GameOver.Identity.Domain.Parents;

namespace GameOver.Identity.UnitTests.Parents;

public sealed class IdentifyParentHandlerTests
{
    private const string TokenEmailAddress = "token@example.com";
    private const string UserInfoEmail = "userinfo@example.com";
    private static readonly DateTimeOffset _expiresAt = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly ProviderAccount _account = new("https://issuer.test", Guid.NewGuid().ToString());
    private readonly string _accessToken = Guid.NewGuid().ToString();
    private IReadRepository<Parent> _parents = null!;
    private IUserInfoClient _userInfo = null!;
    private IdentifyParentHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _parents = Substitute.For<IReadRepository<Parent>>();
        _userInfo = Substitute.For<IUserInfoClient>();
        ReturnUserInfo(new UserInfo(_account.Subject, UserInfoEmail, true));
        _handler = new IdentifyParentHandler(_parents, _userInfo);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Handle_UsesTokenClaims_WhenTokenIsComplete(bool verified)
    {
        // Arrange
        var query = Query(new TokenEmail(TokenEmailAddress, verified));

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        var identity = result.Value.ShouldBeOfType<ParentIdentity>();
        identity.EmailVerified.ShouldBe(verified);
        identity.VerifiedEmail.ShouldBe(verified ? TokenEmailAddress : null);
        await _userInfo.DidNotReceiveWithAnyArgs().GetUserInfo(default!, default, default);
    }

    [Test]
    public async Task Handle_UsesUserInfo_WhenTokenIsVerifiedButHasNoEmail()
    {
        // Arrange
        var query = Query(new TokenEmail(null, true));

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<ParentIdentity>().VerifiedEmail.ShouldBe(UserInfoEmail);
    }

    [Test]
    public async Task Handle_ReturnsUserInfoEmail_WhenTokenHasNoFlag()
    {
        // Arrange
        var query = Query(new TokenEmail(TokenEmailAddress, null));

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        var identity = result.Value.ShouldBeOfType<ParentIdentity>();
        identity.EmailVerified.ShouldBeTrue();
        identity.VerifiedEmail.ShouldBe(UserInfoEmail);
    }

    [TestCase(false)]
    [TestCase(null)]
    public async Task Handle_ReturnsNoEmail_WhenUserInfoDoesNotMarkItVerified(bool? verified)
    {
        // Arrange
        ReturnUserInfo(new UserInfo(_account.Subject, UserInfoEmail, verified));

        // Act
        var result = await _handler.Handle(Query(NoTokenEmail), CancellationToken.None);

        // Assert
        var identity = result.Value.ShouldBeOfType<ParentIdentity>();
        identity.EmailVerified.ShouldBeFalse();
        identity.VerifiedEmail.ShouldBeNull();
    }

    [Test]
    public async Task Handle_ReturnsSubjectMismatch_WhenUserInfoSubjectDiffers()
    {
        // Arrange
        ReturnUserInfo(new UserInfo(Guid.NewGuid().ToString(), UserInfoEmail, true));

        // Act
        var result = await _handler.Handle(Query(NoTokenEmail), CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<SubjectMismatchError>();
    }

    [Test]
    public async Task Handle_ReturnsParentId_WhenParentExists()
    {
        // Arrange
        var id = Guid.NewGuid();
        _parents.FirstOrDefault(Arg.Any<ISpecification<Parent, Guid?>>(), Arg.Any<CancellationToken>()).Returns(id);

        // Act
        var result = await _handler.Handle(Query(NoTokenEmail), CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<ParentIdentity>().ParentId.ShouldBe(id);
    }

    [Test]
    public async Task Handle_ReturnsNullParentId_WhenNoParent()
    {
        // Arrange
        _parents
            .FirstOrDefault(Arg.Any<ISpecification<Parent, Guid?>>(), Arg.Any<CancellationToken>())
            .Returns((Guid?)null);

        // Act
        var result = await _handler.Handle(Query(NoTokenEmail), CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<ParentIdentity>().ParentId.ShouldBeNull();
    }

    [Test]
    public void ToString_OmitsEmail()
    {
        // Arrange
        var identity = new ParentIdentity(Guid.NewGuid(), true, UserInfoEmail);

        // Act
        var text = identity.ToString();

        // Assert
        text.ShouldNotContain(UserInfoEmail);
    }

    private static TokenEmail NoTokenEmail => new(null, null);

    private void ReturnUserInfo(UserInfo info) =>
        _userInfo.GetUserInfo(_accessToken, _expiresAt, Arg.Any<CancellationToken>()).Returns(info);

    private IdentifyParentQuery Query(TokenEmail tokenEmail) => new(_account, _accessToken, _expiresAt, tokenEmail);
}
