using System.Net;
using System.Text.Json.Nodes;
using GameOver.Host.IntegrationTests.Devices;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Devices;

namespace GameOver.Host.IntegrationTests.Policies;

public sealed class GetPolicyTests
{
    private DeviceTokenTestHost _host = null!;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _host = await DeviceTokenTestHost.Create();
        _host.Issuer.EmailVerified = true;
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task GetPolicy_ReturnsUnlimited_WhenNothingIsStored()
    {
        // Arrange
        var (owner, familyId, childId) = await CreateChild();
        var device = await RegisteredDevices.CreateAndSave(_host.Factory.Services, familyId);
        var account = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1001");
        account.MapTo(childId);
        await StoredAccounts.Save(_host.Factory.Services, account);

        // Act
        using var response = await _host.Send(PolicyApi.Get(childId), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.ETag.ShouldNotBeNull().IsWeak.ShouldBeFalse();
        var body = await FamilyApi.Read<JsonObject>(response);
        var expected = PolicyApi.Body(shared: null, (device.Id, null));
        JsonNode.DeepEquals(body, expected).ShouldBeTrue(body.ToJsonString());
        var stored = await StoredPolicies.Find(_host.Factory.Services, familyId, childId);
        stored.ShouldBeNull();
    }

    [Test]
    public async Task GetPolicy_ReturnsPolicy_WhenCallerIsAdmin()
    {
        // Arrange
        var (_, familyId, childId) = await CreateChild();
        var admin = await _host.CreateMemberParent(familyId);

        // Act
        using var response = await _host.Send(PolicyApi.Get(childId), admin.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task GetPolicy_ReturnsNotFound_WhenChildIsUnknown()
    {
        // Arrange
        var (owner, _, _) = await CreateChild();

        // Act
        using var response = await _host.Send(PolicyApi.Get(Guid.NewGuid()), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task GetPolicy_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var (_, _, childId) = await CreateChild();

        // Act and Assert
        await _host.AssertNotFoundForOtherFamilyParent(() => PolicyApi.Get(childId));
    }

    [Test]
    public async Task GetPolicy_ReturnsUnauthorized_WhenCallerIsDevice()
    {
        // Arrange
        var (_, familyId, childId) = await CreateChild();
        var device = await RegisteredDevices.Register(_host, familyId);

        // Act
        using var response = await _host.Send(PolicyApi.Get(childId), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetPolicy_ReturnsUnauthorized_WhenNoToken()
    {
        // Arrange
        using var request = PolicyApi.Get(Guid.NewGuid());

        // Act
        using var response = await _host.Client.SendAsync(request, TestContext.CurrentContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetPolicy_ReturnsForbidden_WhenParentHasNoAccount()
    {
        // Arrange
        var token = _host.Issuer.Issue(Guid.NewGuid().ToString());

        // Act
        using var response = await _host.Send(PolicyApi.Get(Guid.NewGuid()), token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private async Task<(TestParent Owner, Guid FamilyId, Guid ChildId)> CreateChild()
    {
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var child = await FamilyApi.CreateChild(_host, owner, familyId);
        return (owner, familyId, child.Id);
    }
}
