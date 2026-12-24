using System.Net;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed class DeviceAccountTests : TwoFamiliesApiTest
{
    private static readonly object _masha = Account("S-1-5-21-1-2-3-1001", "Masha");
    private static readonly object _petya = Account("S-1-5-21-1-2-3-1002", "Petya");

    [Test]
    public async Task SRV_ACC_01_PutDevicesMeAccounts_ListsAccountWithoutSid_WhenDeviceReports()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await Pair(Owner, "Laptop", cancellationToken);

        // Act
        var reply = await Report(paired, [_masha], cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
        var devices = await GetRequired(Owner, ApiPaths.FamilyDevices(Owner.FamilyId), cancellationToken);
        devices.Read<DeviceResponse[]>().ShouldContain(device => device.Id == paired.DeviceId);
        var list = await GetRequired(Owner, ApiPaths.DeviceAccounts(paired.DeviceId), cancellationToken);
        AssertUnmappedWithoutSid(list);
    }

    [Test]
    public async Task SRV_ACC_01_PutAccount_MapsAccount_WhenChildIsOfFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await PairWithAccounts(Owner, [_masha], cancellationToken);
        var childId = await FamilySetup.AddChild(Api, Owner, "Anna", cancellationToken);
        var account = await FindAccount(paired, "Masha", cancellationToken);

        // Act
        var reply = await Map(Owner, paired, account.Id, childId, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
        var mapped = await FindAccount(paired, "Masha", cancellationToken);
        mapped.ChildId.ShouldBe(childId);
    }

    [Test]
    public async Task SRV_ACC_01_PutAccount_UnmapsAccount_WhenChildIdIsNull()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await PairWithAccounts(Owner, [_masha], cancellationToken);
        var account = await MapToNewChild(paired, "Masha", cancellationToken);

        // Act
        var reply = await Map(Owner, paired, account.Id, null, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
        var unmapped = await FindAccount(paired, "Masha", cancellationToken);
        unmapped.ChildId.ShouldBeNull();
    }

    [Test]
    public async Task SRV_ACC_02_PutDevicesMeAccounts_HidesAccount_WhenReportOmitsIt()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await PairWithAccounts(Owner, [_masha, _petya], cancellationToken);
        await MapToNewChild(paired, "Masha", cancellationToken);

        // Act
        var reply = await Report(paired, [_petya], cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
        var accounts = await ListAccounts(paired, cancellationToken);
        accounts.ShouldHaveSingleItem().DisplayName.ShouldBe("Petya");
    }

    [Test]
    public async Task SRV_ACC_02_PutDevicesMeAccounts_KeepsIdAndChild_WhenAccountReturns()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await PairWithAccounts(Owner, [_masha, _petya], cancellationToken);
        var before = await MapToNewChild(paired, "Masha", cancellationToken);
        var omitted = await Report(paired, [_petya], cancellationToken);
        omitted.Status.ShouldBe(HttpStatusCode.NoContent);

        // Act
        var reply = await Report(paired, [_masha, _petya], cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
        var after = await FindAccount(paired, "Masha", cancellationToken);
        after.Id.ShouldBe(before.Id);
        after.ChildId.ShouldBe(before.ChildId);
    }

    [Test]
    public async Task SRV_ACC_03_DeleteChild_UnmapsOnlyItsAccount_WhenTwoChildrenAreMapped()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await PairWithAccounts(Owner, [_masha, _petya], cancellationToken);
        var first = await MapToNewChild(paired, "Masha", cancellationToken);
        var second = await MapToNewChild(paired, "Petya", cancellationToken);
        var child = ApiPaths.Child(Owner.FamilyId, first.ChildId!.Value);

        // Act
        var reply = await Delete(Owner.Parent, child, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
        var isUnmapped = await BecomesUnmapped(paired, "Masha", cancellationToken);
        isUnmapped.ShouldBeTrue();
        var kept = await FindAccount(paired, "Petya", cancellationToken);
        kept.ChildId.ShouldBe(second.ChildId);
    }

    [Test]
    public async Task SRV_ACC_04_GetFamilyDevices_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;

        // Act
        var reply = await Get(OtherOwner.Parent, ApiPaths.FamilyDevices(Owner.FamilyId), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task SRV_ACC_04_GetDeviceAccounts_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await PairWithAccounts(Owner, [_masha], cancellationToken);

        // Act
        var reply = await Get(OtherOwner.Parent, ApiPaths.DeviceAccounts(paired.DeviceId), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task SRV_ACC_04_PutAccount_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await PairWithAccounts(Owner, [_masha], cancellationToken);
        var account = await MapToNewChild(paired, "Masha", cancellationToken);

        // Act: without a child, only the caller can be the reason for the refusal.
        var reply = await Map(OtherOwner, paired, account.Id, null, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
        var unchanged = await FindAccount(paired, "Masha", cancellationToken);
        unchanged.ChildId.ShouldBe(account.ChildId);
    }

    [Test]
    public async Task SRV_ACC_04_PutAccount_ReturnsNotFound_WhenChildIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await PairWithAccounts(Owner, [_masha], cancellationToken);
        var account = await FindAccount(paired, "Masha", cancellationToken);
        var childId = await FamilySetup.AddChild(Api, OtherOwner, "Anna", cancellationToken);

        // Act
        var reply = await Map(Owner, paired, account.Id, childId, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
        var unchanged = await FindAccount(paired, "Masha", cancellationToken);
        unchanged.ChildId.ShouldBeNull();
    }

    private static object Account(string sid, string displayName) =>
        new
        {
            sid,
            displayName,
            isAdmin = false,
        };

    private static void AssertUnmappedWithoutSid(ApiReply list)
    {
        list.Content.ShouldNotContain("S-1-5");
        var item = list.Json.EnumerateArray().ShouldHaveSingleItem();
        item.EnumerateObject()
            .Select(property => property.Name)
            .ShouldBe(["id", "displayName", "isAdmin", "childId"], ignoreOrder: true);
        var account = list.Read<DeviceAccountResponse[]>().ShouldHaveSingleItem();
        account.DisplayName.ShouldBe("Masha");
        account.IsAdmin.ShouldBeFalse();
        account.ChildId.ShouldBeNull();
    }

    private static async Task<ApiReply> Report(PairedPc paired, object[] accounts, CancellationToken cancellationToken)
    {
        var token = await paired.Pc.AccessToken(cancellationToken);
        return await Api.Put(ApiPaths.CurrentDeviceAccounts, token, new { accounts }, cancellationToken);
    }

    private static async Task<ApiReply> Map(
        FamilyOwner caller,
        PairedPc paired,
        Guid accountId,
        Guid? childId,
        CancellationToken cancellationToken
    )
    {
        var path = ApiPaths.DeviceAccount(paired.DeviceId, accountId);
        return await Put(caller.Parent, path, new { childId }, cancellationToken);
    }

    private static async Task<ApiReply> GetRequired(
        FamilyOwner caller,
        string path,
        CancellationToken cancellationToken
    )
    {
        var reply = await Get(caller.Parent, path, cancellationToken);
        return reply.Require(HttpStatusCode.OK, $"GET {path}");
    }

    private async Task<PairedPc> PairWithAccounts(
        FamilyOwner owner,
        object[] accounts,
        CancellationToken cancellationToken
    )
    {
        var paired = await Pair(owner, "Laptop", cancellationToken);
        var reply = await Report(paired, accounts, cancellationToken);
        reply.Require(HttpStatusCode.NoContent, "Reporting accounts");
        return paired;
    }

    private async Task<DeviceAccountResponse[]> ListAccounts(PairedPc paired, CancellationToken cancellationToken)
    {
        var reply = await GetRequired(Owner, ApiPaths.DeviceAccounts(paired.DeviceId), cancellationToken);
        return reply.Read<DeviceAccountResponse[]>();
    }

    private async Task<DeviceAccountResponse> FindAccount(
        PairedPc paired,
        string displayName,
        CancellationToken cancellationToken
    )
    {
        var accounts = await ListAccounts(paired, cancellationToken);
        return accounts.Single(account => account.DisplayName == displayName);
    }

    private async Task<DeviceAccountResponse> MapToNewChild(
        PairedPc paired,
        string displayName,
        CancellationToken cancellationToken
    )
    {
        var childId = await FamilySetup.AddChild(Api, Owner, displayName, cancellationToken);
        var account = await FindAccount(paired, displayName, cancellationToken);
        var reply = await Map(Owner, paired, account.Id, childId, cancellationToken);
        reply.Require(HttpStatusCode.NoContent, "Mapping an account");
        return account with { ChildId = childId };
    }

    // An integration event unmaps the account after the child's removal is committed.
    private Task<bool> BecomesUnmapped(PairedPc paired, string displayName, CancellationToken cancellationToken)
    {
        return Polling.Until(
            async token =>
            {
                var account = await FindAccount(paired, displayName, token);
                return account.ChildId is null;
            },
            TimeSpan.FromSeconds(15),
            TimeSpan.FromMilliseconds(500),
            cancellationToken
        );
    }
}
