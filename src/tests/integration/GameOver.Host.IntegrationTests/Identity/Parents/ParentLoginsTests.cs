using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Identity.Application;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public sealed class ParentLoginsTests
{
    private static readonly DateTimeOffset _createdAt = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
    private readonly ProviderAccount _account = new("https://issuer.test", Guid.NewGuid().ToString());
    private GameOverFactory _factory = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [SetUp]
    public async Task SetUp()
    {
        var database = await RegistrationDatabase.Create();
        _factory = new GameOverFactory(database.ConnectionString);
    }

    [TearDown]
    public async Task TearDown() => await _factory.DisposeAsync();

    [Test]
    public async Task Add_CreatesUserWithoutEmailAndLogin_WhenSaved()
    {
        // Arrange
        var id = await AddAccount();
        await using var scope = _factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        // Act
        var user = await context.Users.AsNoTracking().SingleAsync(Cancellation);
        var login = await context.UserLogins.AsNoTracking().SingleAsync(Cancellation);

        // Assert
        user.Id.ShouldBe(id);
        user.Email.ShouldBeNull();
        user.UserName.ShouldBeNull();
        user.EmailConfirmed.ShouldBeFalse();
        user.CreatedAt.ShouldBe(_createdAt);
        login.UserId.ShouldBe(id);
        login.LoginProvider.ShouldBe(_account.Issuer);
        login.ProviderKey.ShouldBe(_account.Subject);
        login.ProviderDisplayName.ShouldBeNull();
    }

    [Test]
    public async Task FindParentId_ReturnsId_WhenLoginExists()
    {
        // Arrange
        var id = await AddAccount();
        await using var scope = _factory.Services.CreateAsyncScope();
        var logins = scope.ServiceProvider.GetRequiredService<IParentLogins>();

        // Act
        var result = await logins.FindParentId(_account, Cancellation);

        // Assert
        result.ShouldBe(id);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task FindParentId_ReturnsNull_WhenSubjectDiffersOrIssuerDiffers(bool differentIssuer)
    {
        // Arrange
        await AddAccount();
        await using var scope = _factory.Services.CreateAsyncScope();
        var logins = scope.ServiceProvider.GetRequiredService<IParentLogins>();
        var other = differentIssuer
            ? _account with
            {
                Issuer = "https://other-issuer.test",
            }
            : _account with
            {
                Subject = Guid.NewGuid().ToString(),
            };

        // Act
        var result = await logins.FindParentId(other, Cancellation);

        // Assert
        result.ShouldBeNull();
    }

    private async Task<Guid> AddAccount()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var logins = scope.ServiceProvider.GetRequiredService<IParentLogins>();
        var id = logins.Add(_account, _createdAt);
        var unitOfWork = scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(IdentityModule.Key);
        await unitOfWork.SaveChanges(Cancellation);
        return id;
    }
}
