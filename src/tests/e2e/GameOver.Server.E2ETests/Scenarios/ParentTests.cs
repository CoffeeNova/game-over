using System.Net;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Oidc;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed class ParentTests : ApiTest
{
    [Test]
    public async Task SRV_PAR_01_GetParentsMe_ReturnsNotFound_WhenParentHasNoAccount()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var parent = await NewParent(cancellationToken);

        // Act
        var reply = await Get(parent, ApiPaths.CurrentParent, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task SRV_PAR_01_PostParents_ReturnsCreated_WhenAccountIsNew()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var parent = await NewParent(cancellationToken);

        // Act
        var reply = await Post(parent, ApiPaths.Parents, null, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Created);
        reply.Location.ShouldBe("/api/v1/parents/me");
        var created = reply.Read<ParentResponse>();
        created.EmailVerified.ShouldBeTrue();
        var read = await Get(parent, ApiPaths.CurrentParent, cancellationToken);
        read.Status.ShouldBe(HttpStatusCode.OK);
        read.Read<ParentResponse>().ShouldBe(created);
    }

    [Test]
    public async Task SRV_PAR_02_PostParents_ReturnsSameAccount_WhenAccountExists()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var parent = await NewParent(cancellationToken);
        var created = await CreateAccount(parent, cancellationToken);

        // Act
        var reply = await Post(parent, ApiPaths.Parents, null, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        reply.Read<ParentResponse>().ParentId.ShouldBe(created.ParentId);
    }

    [Test]
    public async Task SRV_PAR_05_PostParents_CopiesFirstName_WhenTokenHasProfileScope()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var parent = await NewParent("Pat", cancellationToken);

        // Act
        var reply = await Post(parent, ApiPaths.Parents, null, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Created);
        reply.Read<ParentResponse>().Login.ShouldBe("Pat");
        var read = await Get(parent, ApiPaths.CurrentParent, cancellationToken);
        read.Status.ShouldBe(HttpStatusCode.OK);
        read.Read<ParentResponse>().Login.ShouldBe("Pat");
    }

    [Test]
    public async Task SRV_PAR_05_PostParents_UpdatesLogin_WhenFirstNameChanged()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var parent = await NewParent("Pat", cancellationToken);
        var created = await CreateAccount(parent, cancellationToken);
        await parent.ChangeFirstName("Sam", cancellationToken);
        var token = await parent.RenewAccessToken(cancellationToken);

        // Act
        var reply = await Api.Post(ApiPaths.Parents, token, null, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        var updated = reply.Read<ParentResponse>();
        updated.ParentId.ShouldBe(created.ParentId);
        updated.Login.ShouldBe("Sam");
    }

    [Test]
    public async Task SRV_PAR_05_PostParents_KeepsLogin_WhenTokenHasNoProfileScope()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var parent = await NewParent("Pat", cancellationToken);
        await CreateAccount(parent, cancellationToken);
        var token = await parent.NewAccessToken(PanelClient, ["openid", "email"], cancellationToken);

        // Act
        var reply = await Api.Post(ApiPaths.Parents, token, null, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        reply.Read<ParentResponse>().Login.ShouldBe("Pat");
    }

    private static OidcClientCredentials PanelClient => new(E2EStack.Settings.ClientId, E2EStack.Settings.ClientSecret);

    private static async Task<ParentResponse> CreateAccount(
        Parents.ParentSession parent,
        CancellationToken cancellationToken
    )
    {
        var token = await parent.AccessToken(cancellationToken);
        return await FamilySetup.CreateParentAccount(Api, token, cancellationToken);
    }
}
