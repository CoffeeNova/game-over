using System.Net;
using System.Text.Json.Nodes;
using GameOver.Devices.Domain.Accounts;
using GameOver.Host.IntegrationTests.Devices;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Devices;
using GameOver.Policies.Domain.Limits;

namespace GameOver.Host.IntegrationTests.Policies;

public sealed class UnlinkedDeviceTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";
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
    public async Task PutAccountMapping_ResetsDeviceLimit_WhenAccountIsUnmappedAndMappedAgain()
    {
        // Arrange
        var (owner, familyId, childId) = await CreateChild();
        var device = await RegisteredDevices.Register(_host, familyId);
        var account = await ReportAndMap(owner, familyId, childId, device.DeviceId, device.Token);
        await SaveLimits(owner, childId, device.DeviceId);
        await Map(owner, account, childId: null);

        // Act
        await Map(owner, account, childId);

        // Assert
        var policy = await ReadPolicy(owner, childId);
        var expected = PolicyApi.Body(120, (device.DeviceId, null));
        JsonNode.DeepEquals(policy, expected).ShouldBeTrue(policy.ToJsonString());
        var versions = await StoredPolicies.Versions(_host.Factory.Services, familyId, childId);
        versions[^1].Reason.ShouldBe(PolicyChangeReason.DeviceUnlinked);
        versions[^1].ChangedBy.ShouldBeNull();
    }

    [Test]
    public async Task PutAccounts_KeepsLimit_WhenMappedAccountDisappearsFromReport()
    {
        // Arrange
        var (owner, familyId, childId) = await CreateChild();
        var device = await RegisteredDevices.Register(_host, familyId);
        await ReportAndMap(owner, familyId, childId, device.DeviceId, device.Token);
        await SaveLimits(owner, childId, device.DeviceId);

        // Act
        using var response = await AccountApi.Report(
            _host,
            device.Token,
            AccountApi.Account("S-1-5-21-1-2-3-1002")
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var policy = await ReadPolicy(owner, childId);
        var expected = PolicyApi.Body(120, (device.DeviceId, 60));
        JsonNode.DeepEquals(policy, expected).ShouldBeTrue(policy.ToJsonString());
    }

    private async Task<(TestParent Owner, Guid FamilyId, Guid ChildId)> CreateChild()
    {
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var child = await FamilyApi.CreateChild(_host, owner, familyId);
        return (owner, familyId, child.Id);
    }

    private async Task<DeviceAccount> ReportAndMap(
        TestParent owner,
        Guid familyId,
        Guid childId,
        Guid deviceId,
        string token
    )
    {
        using var report = await AccountApi.Report(_host, token, AccountApi.Account(Sid));
        report.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var accounts = await StoredAccounts.List(_host.Factory.Services, familyId, deviceId);
        var account = accounts.ShouldHaveSingleItem();
        await Map(owner, account, childId);
        return account;
    }

    private async Task Map(TestParent owner, DeviceAccount account, Guid? childId)
    {
        var path = $"{AccountApi.AccountsPath(account.DeviceId)}/{account.Id}";
        var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(new { childId }) };
        using var response = await _host.Send(request, owner.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private async Task SaveLimits(TestParent owner, Guid childId, Guid deviceId)
    {
        using var read = await _host.Send(PolicyApi.Get(childId), owner.Token);
        var tag = read.Headers.ETag.ShouldNotBeNull().Tag;
        var request = PolicyApi.Put(childId, tag, PolicyApi.Body(120, (deviceId, 60)));
        using var saved = await _host.Send(request, owner.Token);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<JsonObject> ReadPolicy(TestParent owner, Guid childId)
    {
        using var response = await _host.Send(PolicyApi.Get(childId), owner.Token);
        return await FamilyApi.Read<JsonObject>(response);
    }
}
