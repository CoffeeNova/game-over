using GameOver.Identity.Application.Parents;
using GameOver.Identity.Application.Parents.IdentifyParent;

namespace GameOver.Identity.UnitTests.Parents;

public sealed class IdentifyParentHandlerTests
{
    private static readonly DateTimeOffset _expiresAt = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly ProviderAccount _account = new("https://issuer.test", Guid.NewGuid().ToString());
    private readonly string _accessToken = Guid.NewGuid().ToString();
    private IParentLogins _logins = null!;
    private IUserInfoClient _userInfo = null!;
    private IdentifyParentHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _logins = Substitute.For<IParentLogins>();
        _userInfo = Substitute.For<IUserInfoClient>();
        _userInfo
            .GetUserInfo(_accessToken, _expiresAt, Arg.Any<CancellationToken>())
            .Returns(new UserInfo(_account.Subject, true));
        _handler = new IdentifyParentHandler(_logins, _userInfo);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Handle_UsesTokenClaim_WhenEmailVerifiedClaimIsPresent(bool verified)
    {
        // Arrange
        var query = Query(verified);

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<ParentIdentity>().EmailVerified.ShouldBe(verified);
        await _userInfo.DidNotReceiveWithAnyArgs().GetUserInfo(default!, default, default);
    }

    [Test]
    public async Task Handle_ReturnsUserInfoFlag_WhenClaimIsAbsent()
    {
        // Arrange
        var query = Query(null);

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<ParentIdentity>().EmailVerified.ShouldBeTrue();
    }

    [Test]
    public async Task Handle_ReturnsFalse_WhenNeitherTokenNorUserInfoHasFlag()
    {
        // Arrange
        _userInfo
            .GetUserInfo(_accessToken, _expiresAt, Arg.Any<CancellationToken>())
            .Returns(new UserInfo(_account.Subject, null));

        // Act
        var result = await _handler.Handle(Query(null), CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<ParentIdentity>().EmailVerified.ShouldBeFalse();
    }

    [Test]
    public async Task Handle_ReturnsSubjectMismatch_WhenUserInfoSubjectDiffers()
    {
        // Arrange
        _userInfo
            .GetUserInfo(_accessToken, _expiresAt, Arg.Any<CancellationToken>())
            .Returns(new UserInfo(Guid.NewGuid().ToString(), true));

        // Act
        var result = await _handler.Handle(Query(null), CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<SubjectMismatchError>();
    }

    [Test]
    public async Task Handle_ReturnsParentId_WhenLoginExists()
    {
        // Arrange
        var id = Guid.NewGuid();
        _logins.FindParentId(_account, Arg.Any<CancellationToken>()).Returns(id);

        // Act
        var result = await _handler.Handle(Query(true), CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<ParentIdentity>().ParentId.ShouldBe(id);
    }

    [Test]
    public async Task Handle_ReturnsNullParentId_WhenNoLogin()
    {
        // Arrange
        _logins.FindParentId(_account, Arg.Any<CancellationToken>()).Returns((Guid?)null);

        // Act
        var result = await _handler.Handle(Query(true), CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<ParentIdentity>().ParentId.ShouldBeNull();
    }

    private IdentifyParentQuery Query(bool? verified) => new(_account, _accessToken, _expiresAt, verified);
}
