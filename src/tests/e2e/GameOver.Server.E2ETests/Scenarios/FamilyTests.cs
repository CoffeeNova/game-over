using System.Net;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Parents;
using GameOver.Server.E2ETests.Provider;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed class FamilyTests : ApiTest
{
    private FamilyOwner? _owner;
    private FamilyOwner? _otherOwner;

    private FamilyOwner Owner => _owner ?? throw new InvalidOperationException("The family is not set up.");
    private FamilyOwner OtherOwner =>
        _otherOwner ?? throw new InvalidOperationException("The other family is not set up.");

    [OneTimeSetUp]
    public async Task SetUpFamilies()
    {
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        _owner = await NewOwner(cancellationToken);
        _otherOwner = await NewOwner(cancellationToken);
    }

    [Test]
    public async Task SRV_FAM_01_PostFamilies_ReturnsFamilyWithOwner_WhenParentIsVerified()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var parent = await NewParentAccount(cancellationToken);

        // Act
        var reply = await Post(parent, ApiPaths.Families, Family("Smith"), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Created);
        var family = reply.Read<FamilyResponse>();
        reply.Location.ShouldBe($"/api/v1/families/{family.Id}");
        AssertOnlyOwner(family, parent);
        var read = await Get(parent, $"/api/v1/families/{family.Id}", cancellationToken);
        read.Status.ShouldBe(HttpStatusCode.OK);
        (read.Content == reply.Content).ShouldBeTrue("the read family equals the created one");
    }

    [Test]
    public async Task SRV_FAM_02_PostFamilies_ReturnsForbidden_WhenEmailIsUnverified()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var parent = await NewUnverifiedParent(cancellationToken);

        // Act
        var reply = await Post(parent, ApiPaths.Families, Family("Smith"), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Forbidden);
        reply.Json.GetProperty("type").GetString().ShouldBe("email-verification-required");
    }

    [Test]
    public async Task SRV_FAM_02_GetFamilies_ReturnsEmptyList_WhenRefusedParentVerifiesEmail()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var parent = await NewUnverifiedParent(cancellationToken);
        var refused = await Post(parent, ApiPaths.Families, Family("Smith"), cancellationToken);
        refused.Status.ShouldBe(HttpStatusCode.Forbidden);
        await parent.ChangeEmail(EmailState.Verified, cancellationToken);
        var token = await parent.RenewAccessToken(cancellationToken);

        // Act
        var reply = await Api.Get(ApiPaths.Families, token, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        reply.Read<FamilySummaryResponse[]>().ShouldBeEmpty();
    }

    [Test]
    public async Task SRV_FAM_03_PostFamilies_ReturnsConflict_WhenParentHasFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;

        // Act
        var reply = await Post(Owner.Parent, ApiPaths.Families, Family("Jones"), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Conflict);
        var list = await Get(Owner.Parent, ApiPaths.Families, cancellationToken);
        list.Read<FamilySummaryResponse[]>().ShouldHaveSingleItem().Id.ShouldBe(Owner.FamilyId);
    }

    [Test]
    public async Task SRV_FAM_04_GetFamily_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;

        // Act
        var reply = await Get(OtherOwner.Parent, ApiPaths.Family(Owner.FamilyId), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task SRV_FAM_05_PostChildren_ReturnsCreated_WhenProfileIsValid()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var body = new { displayName = "Anna", avatar = "fox" };

        // Act
        var reply = await Post(Owner.Parent, ApiPaths.Children(Owner.FamilyId), body, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Created);
        var child = reply.Read<ChildProfileResponse>();
        child.DisplayName.ShouldBe("Anna");
        child.Avatar.ShouldBe("fox");
        reply.Location.ShouldBe($"/api/v1/families/{Owner.FamilyId}/children/{child.Id}");
        var read = await ReadChild(child.Id, cancellationToken);
        read.ShouldBe(child);
    }

    [Test]
    public async Task SRV_FAM_05_PutChild_ReplacesProfile_WhenAvatarIsNull()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await FamilySetup.AddChild(Api, Owner, "Anna", cancellationToken);

        // Act
        var reply = await PutChild(Owner.Parent, childId, "Annie", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        reply.Read<ChildProfileResponse>().ShouldBe(new ChildProfileResponse(childId, "Annie", null));
    }

    [Test]
    public async Task SRV_FAM_05_DeleteChild_RemovesChild_WhenChildExists()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await FamilySetup.AddChild(Api, Owner, "Anna", cancellationToken);

        // Act
        var reply = await DeleteChild(Owner.Parent, childId, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
        var read = await Get(Owner.Parent, ApiPaths.Child(Owner.FamilyId, childId), cancellationToken);
        read.Status.ShouldBe(HttpStatusCode.NotFound);
        var family = await Get(Owner.Parent, ApiPaths.Family(Owner.FamilyId), cancellationToken);
        family.Read<FamilyResponse>().Children.ShouldNotContain(child => child.Id == childId);
    }

    [Test]
    public async Task SRV_FAM_06_GetChild_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await FamilySetup.AddChild(Api, Owner, "Anna", cancellationToken);

        // Act
        var reply = await Get(OtherOwner.Parent, ApiPaths.Child(Owner.FamilyId, childId), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task SRV_FAM_06_PutChild_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await FamilySetup.AddChild(Api, Owner, "Anna", cancellationToken);

        // Act
        var reply = await PutChild(OtherOwner.Parent, childId, "Annie", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
        var child = await ReadChild(childId, cancellationToken);
        child.ShouldBe(new ChildProfileResponse(childId, "Anna", "fox"));
    }

    [Test]
    public async Task SRV_FAM_06_DeleteChild_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await FamilySetup.AddChild(Api, Owner, "Anna", cancellationToken);

        // Act
        var reply = await DeleteChild(OtherOwner.Parent, childId, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
        var child = await ReadChild(childId, cancellationToken);
        child.ShouldBe(new ChildProfileResponse(childId, "Anna", "fox"));
    }

    private static object Family(string name) => new { name, timeZone = "Europe/Berlin" };

    private static void AssertOnlyOwner(FamilyResponse family, ParentSession parent)
    {
        family.Name.ShouldBe("Smith");
        family.TimeZone.ShouldBe("Europe/Berlin");
        family.Children.ShouldBeEmpty();
        family.Members.Count.ShouldBe(1);
        var member = family.Members[0];
        member.Role.ShouldBe("Owner");
        member.Login.ShouldBe("E2E");
        (member.Email == parent.Email).ShouldBeTrue("member email");
    }

    // The email changes before the first API call: the API keeps the userinfo answer for the lifetime of a token.
    private async Task<ParentSession> NewUnverifiedParent(CancellationToken cancellationToken)
    {
        var parent = await NewParent(cancellationToken);
        await parent.ChangeEmail(EmailState.Unverified, cancellationToken);
        var token = await parent.AccessToken(cancellationToken);
        await FamilySetup.CreateParentAccount(Api, token, cancellationToken);
        return parent;
    }

    private async Task<ChildProfileResponse> ReadChild(Guid childId, CancellationToken cancellationToken)
    {
        var reply = await Get(Owner.Parent, ApiPaths.Child(Owner.FamilyId, childId), cancellationToken);
        reply.Status.ShouldBe(HttpStatusCode.OK);
        return reply.Read<ChildProfileResponse>();
    }

    private async Task<ApiReply> PutChild(
        ParentSession caller,
        Guid childId,
        string displayName,
        CancellationToken cancellationToken
    )
    {
        var token = await caller.AccessToken(cancellationToken);
        var body = new { displayName, avatar = (string?)null };
        return await Api.Put(ApiPaths.Child(Owner.FamilyId, childId), token, body, cancellationToken);
    }

    private async Task<ApiReply> DeleteChild(ParentSession caller, Guid childId, CancellationToken cancellationToken)
    {
        var token = await caller.AccessToken(cancellationToken);
        return await Api.Delete(ApiPaths.Child(Owner.FamilyId, childId), token, cancellationToken);
    }
}
