using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using GameOver.Devices.Domain.Accounts;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Devices;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class MapAccountTests
{
    private DeviceTokenTestHost _host = null!;
    private const string Sid = "S-1-5-21-1-2-3-1001";
    private const string OtherSid = "S-1-5-21-1-2-3-1002";
    private const string Name = "PrivateName 815";

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _host = await DeviceTokenTestHost.Create();
        _host.Issuer.EmailVerified = true;
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PutAccountMapping_MapsAndUnmaps_WhenChildIsOfSameFamily()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var childId = await CreateChild(owner, familyId);
        var device = await RegisteredDevices.CreateAndSave(_host.Factory.Services, familyId);
        var first = StoredAccounts.Create(device, Sid);
        var second = StoredAccounts.Create(device, OtherSid);
        await StoredAccounts.Save(_host.Factory.Services, first, second);
        using var mapFirst = await Map(first, childId, owner.Token);
        using var mapSecond = await Map(second, childId, owner.Token);

        // Act
        using var unmap = await Map(first, childId: null, owner.Token);

        // Assert
        mapFirst.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        mapSecond.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        unmap.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var list = await _host.Send(
            new HttpRequestMessage(HttpMethod.Get, AccountApi.AccountsPath(device.Id)),
            owner.Token
        );
        var accounts = await FamilyApi.Read<JsonArray>(list);
        var mappings = accounts.ToDictionary(
            account => account!["id"]!.GetValue<Guid>(),
            account => account!["childId"]?.GetValue<Guid>()
        );
        mappings[first.Id].ShouldBeNull();
        mappings[second.Id].ShouldBe(childId);
    }

    [Test]
    public async Task PutAccountMapping_LeavesNoOutboxRow_WhenAccountIsUnmapped()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var childId = await CreateChild(owner, familyId);
        var account = await SaveAccount(familyId, childId);

        // Act
        using var response = await Map(account, childId: null, owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var undelivered = await StoredOutbox.Count(_host.Database.ConnectionString, "devices", familyId);
        undelivered.ShouldBe(0);
    }

    [Test]
    public async Task PutAccountMapping_ReturnsNotFound_WhenChildIsOfOtherFamily()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var (stranger, strangerFamilyId) = await FamilyApi.CreateFamily(_host);
        var strangerChild = await CreateChild(stranger, strangerFamilyId);
        var account = await SaveAccount(familyId);
        var both = await _host.CreateMemberParent(familyId);
        await FamilyMemberDatabase.Add(_host.Database.ConnectionString, strangerFamilyId, both.ParentId, Cancellation);

        // Act
        using var asOwner = await Map(account, strangerChild, owner.Token);
        using var asMemberOfBoth = await Map(account, strangerChild, both.Token);

        // Assert
        asOwner.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        asMemberOfBoth.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var stored = await Stored(account);
        stored.ChildId.ShouldBeNull();
    }

    [Test]
    public async Task PutAccountMapping_ReturnsSameBody_WhenTargetIsForeignOrUnknown()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var (stranger, strangerFamilyId) = await FamilyApi.CreateFamily(_host);
        var strangerChild = await CreateChild(stranger, strangerFamilyId);
        var account = await SaveAccount(familyId);
        var foreign = await SaveAccount(strangerFamilyId);

        // Act
        var foreignDevice = await NotFoundBody(foreign, childId: null, owner.Token);
        var foreignChild = await NotFoundBody(account, strangerChild, owner.Token);
        var unknownChild = await NotFoundBody(account, Guid.NewGuid(), owner.Token);

        // Assert
        foreignChild.ShouldBe(foreignDevice);
        unknownChild.ShouldBe(foreignDevice);
    }

    [Test]
    public async Task PutAccountMapping_ReturnsBadRequest_WhenChildIdIsMissing()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var parent = await _host.CreateMemberParent(familyId);
        var childId = Guid.NewGuid();
        var account = await SaveAccount(familyId, childId);
        var request = new HttpRequestMessage(HttpMethod.Put, Path(account))
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };

        // Act
        using var response = await _host.Send(request, parent.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var stored = await Stored(account);
        stored.ChildId.ShouldBe(childId);
    }

    [Test]
    public async Task PutAccountMapping_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var account = await SaveAccount(Guid.NewGuid());

        // Act
        var map = () => _host.AssertNotFoundForOtherFamilyParent(() => Request(account, childId: null));

        // Assert
        await map();
    }

    [Test]
    public async Task PutAccountMapping_ReturnsUnauthorized_WhenCallerIsDevice()
    {
        // Arrange
        var device = await RegisteredDevices.Register(_host, Guid.NewGuid());
        var account = await SaveAccount(device.FamilyId);

        // Act
        using var response = await _host.Send(Request(account, childId: null), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PutAccountMapping_ReturnsUnauthorized_WhenNoToken()
    {
        // Arrange
        var account = await SaveAccount(Guid.NewGuid());
        using var request = Request(account, childId: null);

        // Act
        using var response = await _host.Client.SendAsync(request, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PutAccountMapping_ReturnsForbidden_WhenParentHasNoAccount()
    {
        // Arrange
        var account = await SaveAccount(Guid.NewGuid());
        var token = _host.Issuer.Issue(Guid.NewGuid().ToString());

        // Act
        using var response = await _host.Send(Request(account, childId: null), token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task PutAccountMapping_LogsOnlyIds_WhenAccountIsMapped()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var childId = await CreateChild(owner, familyId);
        var account = await SaveAccount(familyId);
        _host.ClearLogs();

        // Act
        using var response = await Map(account, childId, owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _host.ShouldNotLogAny([Sid, Name]);
        _host.LogTexts().ShouldContain(text => text.Contains(account.Id.ToString(), StringComparison.Ordinal));
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static string Path(DeviceAccount account) => $"{AccountApi.AccountsPath(account.DeviceId)}/{account.Id}";

    private static HttpRequestMessage Request(DeviceAccount account, Guid? childId) =>
        new(HttpMethod.Put, Path(account)) { Content = JsonContent.Create(new { childId }) };

    private Task<HttpResponseMessage> Map(DeviceAccount account, Guid? childId, string token) =>
        _host.Send(Request(account, childId), token);

    private async Task<string> NotFoundBody(DeviceAccount account, Guid? childId, string token)
    {
        using var response = await Map(account, childId, token);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        if (body.Length == 0)
            return body;

        var problem = JsonNode.Parse(body)!.AsObject();
        problem.Remove("traceId");
        return problem.ToJsonString();
    }

    private async Task<Guid> CreateChild(TestParent parent, Guid familyId)
    {
        var child = await FamilyApi.CreateChild(_host, parent, familyId);
        return child.Id;
    }

    private async Task<DeviceAccount> SaveAccount(Guid familyId, Guid? childId = null)
    {
        var device = await RegisteredDevices.CreateAndSave(_host.Factory.Services, familyId);
        var account = StoredAccounts.Create(device, Sid, Name);
        if (childId is { } mapped)
            account.MapTo(mapped);
        await StoredAccounts.Save(_host.Factory.Services, account);
        return account;
    }

    private async Task<DeviceAccount> Stored(DeviceAccount account)
    {
        var rows = await StoredAccounts.List(_host.Factory.Services, account.FamilyId, account.DeviceId);
        return rows.ShouldHaveSingleItem();
    }
}
