using System.Net;
using System.Net.Http.Headers;
using GameOver.Host.IntegrationTests.Families.ScopeTest;
using GameOver.Host.IntegrationTests.Identity;

namespace GameOver.Host.IntegrationTests.Families;

[TestFixture]
public sealed class FamilyScopeTests
{
    private FamilyScopeTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task OneTimeSetUp() => _host = await FamilyScopeTestHost.Create();

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _host.DisposeAsync();

    [Test]
    public async Task GetScopedItem_ReturnsItem_WhenParentIsMember()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var itemId = await _host.SeedItem(familyId);
        var parent = await MemberParent(familyId);

        // Act
        using var response = await Get(ItemUrl(itemId), parent.Token);
        var body = await response.Content.ReadFromJsonAsync<ScopedItemResponse>(Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(new ScopedItemResponse(itemId, familyId));
    }

    [Test]
    public async Task GetScopedItem_ReturnsNotFound_WhenParentIsMemberOfOtherFamily()
    {
        // Arrange
        var itemId = await _host.SeedItem(Guid.NewGuid());

        // Act
        // Assert
        await _host.AssertNotFoundForOtherFamilyParent(() => Request(ItemUrl(itemId)));
    }

    [Test]
    public async Task GetScopedItem_ReturnsNotFound_WhenParentHasNoMembership()
    {
        // Arrange
        var itemId = await _host.SeedItem(Guid.NewGuid());
        var parent = await _host.CreateParent();

        // Act
        using var response = await Get(ItemUrl(itemId), parent.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task GetScopedItem_ReturnsNotFound_WhenMembershipWasRemoved()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var itemId = await _host.SeedItem(familyId);
        var parent = await MemberParent(familyId);
        using var before = await Get(ItemUrl(itemId), parent.Token);
        before.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Act
        await FamilyMemberDatabase.Remove(_host.Database.ConnectionString, familyId, parent.ParentId, Cancellation);
        using var after = await Get(ItemUrl(itemId), parent.Token);

        // Assert
        after.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task GetScopedItems_ExcludesOtherFamilies_WhenParentIsMemberOfOneFamily()
    {
        // Arrange
        var ownItemId = await _host.SeedItem(Guid.NewGuid());

        // Act
        // Assert
        await _host.AssertOtherFamilyParentSeesNone(() => Request(FamilyScopeTestHost.ScopedItems), [ownItemId]);
    }

    [Test]
    public async Task GetScopedItems_ReturnsBothFamilies_WhenParentIsMemberOfTwoFamilies()
    {
        // Arrange
        var (parent, own, other) = await ParentOfTwoFamiliesWithOneOtherItem();

        // Act
        using var response = await Get(FamilyScopeTestHost.ScopedItems, parent.Token);
        var items = await response.Content.ReadFromJsonAsync<List<ScopedItemResponse>>(Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ids = items.ShouldNotBeNull().Select(item => item.Id).ToList();
        ids.ShouldContain(own[0]);
        ids.ShouldContain(own[1]);
        ids.ShouldNotContain(other);
    }

    [Test]
    public async Task GetDeviceScopedItem_ReturnsItem_WhenDeviceBelongsToFamily()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var itemId = await _host.SeedItem(familyId);
        var device = await _host.CreateDevice(familyId);

        // Act
        using var response = await Get(DeviceItemUrl(itemId), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task GetDeviceScopedItem_ReturnsNotFound_WhenDeviceBelongsToOtherFamily()
    {
        // Arrange
        var itemId = await _host.SeedItem(Guid.NewGuid());

        // Act
        // Assert
        await _host.AssertNotFoundForOtherFamilyDevice(() => Request(DeviceItemUrl(itemId)));
    }

    [Test]
    public async Task GetScopedItem_ReturnsNotFound_WhenRouteIsUnknown()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await Get($"/test/unknown/{Guid.NewGuid()}", parent.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static string ItemUrl(Guid id) => $"{FamilyScopeTestHost.ScopedItems}/{id}";

    private static string DeviceItemUrl(Guid id) => $"{FamilyScopeTestHost.DeviceScopedItems}/{id}";

    private static HttpRequestMessage Request(string url) => new(HttpMethod.Get, url);

    private async Task<TestParent> MemberParent(Guid familyId)
    {
        var parent = await _host.CreateParent();
        await FamilyMemberDatabase.Add(_host.Database.ConnectionString, familyId, parent.ParentId, Cancellation);
        return parent;
    }

    // Returns the parent, the IDs of one item in each of the parent's two families, and the ID of another family's item.
    private async Task<(TestParent Parent, Guid[] OwnItems, Guid OtherItem)> ParentOfTwoFamiliesWithOneOtherItem()
    {
        Guid[] families = [Guid.NewGuid(), Guid.NewGuid()];
        var parent = await _host.CreateParent();
        List<Guid> own = [];
        foreach (var familyId in families)
        {
            await FamilyMemberDatabase.Add(_host.Database.ConnectionString, familyId, parent.ParentId, Cancellation);
            own.Add(await _host.SeedItem(familyId));
        }

        return (parent, [.. own], await _host.SeedItem(Guid.NewGuid()));
    }

    private async Task<HttpResponseMessage> Get(string url, string token)
    {
        using var request = Request(url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _host.Client.SendAsync(request, Cancellation);
    }
}
