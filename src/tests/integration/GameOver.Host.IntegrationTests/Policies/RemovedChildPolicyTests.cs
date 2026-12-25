using System.Net;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Parents;
using GameOver.Policies.Domain.Limits;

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
        var path = $"{FamilyApi.FamiliesPath}/{familyId}/children/{childId}";

        // Act
        using var response = await _host.Send(new HttpRequestMessage(HttpMethod.Delete, path), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var removed = await Stored(familyId, childId);
        var sibling = await Stored(familyId, siblingId);
        removed.Policy.ShouldBeNull();
        removed.Versions.ShouldBeEmpty();
        sibling.Policy.ShouldNotBeNull();
        sibling.Versions.ShouldHaveSingleItem();
    }

    private async Task<(ChildPolicy? Policy, IReadOnlyList<ChildPolicyVersion> Versions)> Stored(
        Guid familyId,
        Guid childId
    )
    {
        var policy = await StoredPolicies.Find(_host.Factory.Services, familyId, childId);
        var versions = await StoredPolicies.Versions(_host.Factory.Services, familyId, childId);
        return (policy, versions);
    }

    private async Task<Guid> CreateChildWithPolicy(TestParent owner, Guid familyId)
    {
        var child = await FamilyApi.CreateChild(_host, owner, familyId);
        var tag = await PolicyApi.ReadTag(_host, owner, child.Id);
        using var saved = await _host.Send(PolicyApi.Put(child.Id, tag, PolicyApi.Body(60)), owner.Token);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        return child.Id;
    }
}
