using System.Net;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Parents;

namespace GameOver.Host.IntegrationTests.Policies;

public sealed class RemovedChildPolicyTests
{
    private ParentTokenTestHost _host = null!;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _host = await ParentTokenTestHost.Create();
        _host.Issuer.EmailVerified = true;
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task DeleteChild_RemovesPolicyAndVersions_WhenChildHasPolicy()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var childId = await CreateChildWithPolicy(owner, familyId);
        var siblingId = await CreateChildWithPolicy(owner, familyId);
        var request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"{FamilyApi.FamiliesPath}/{familyId}/children/{childId}"
        );

        // Act
        using var response = await _host.Send(request, owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var services = _host.Factory.Services;
        var removed = await StoredPolicies.Find(services, familyId, childId);
        var removedVersions = await StoredPolicies.Versions(services, familyId, childId);
        var sibling = await StoredPolicies.Find(services, familyId, siblingId);
        var siblingVersions = await StoredPolicies.Versions(services, familyId, siblingId);
        removed.ShouldBeNull();
        removedVersions.ShouldBeEmpty();
        sibling.ShouldNotBeNull();
        siblingVersions.ShouldHaveSingleItem();
    }

    private async Task<Guid> CreateChildWithPolicy(TestParent owner, Guid familyId)
    {
        var child = await FamilyApi.CreateChild(_host, owner, familyId);
        using var read = await _host.Send(PolicyApi.Get(child.Id), owner.Token);
        var tag = read.Headers.ETag.ShouldNotBeNull().Tag;
        using var saved = await _host.Send(PolicyApi.Put(child.Id, tag, PolicyApi.Body(60)), owner.Token);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        return child.Id;
    }
}
