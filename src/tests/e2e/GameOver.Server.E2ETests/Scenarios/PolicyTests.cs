using System.Net;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Stack;
using static GameOver.Server.E2ETests.Scenarios.DeviceAccountSteps;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed class PolicyTests : TwoFamiliesApiTest
{
    private const string Monday = "monday";

    [Test]
    public async Task SRV_POL_01_GetPolicy_ReturnsUnlimited_WhenNothingIsStored()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await NewChild(cancellationToken);

        // Act
        var reply = await Get(Owner.Parent, ApiPaths.Policy(childId), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        reply.ETag.ShouldNotBeNull().ShouldStartWith("\"");
        var policy = reply.Read<ChildPolicyResponse>();
        policy.Shared.Values.ShouldAllBe(minutes => minutes == null);
        policy.Shared.Count.ShouldBe(7);
        policy.Devices.ShouldBeEmpty();
    }

    [Test]
    public async Task SRV_POL_01_PutPolicy_StoresLimits_WhenTagIsCurrent()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await NewChild(cancellationToken);
        var tag = await ReadTag(childId, cancellationToken);

        // Act
        var reply = await Save(childId, tag, Body(120), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        var read = await Get(Owner.Parent, ApiPaths.Policy(childId), cancellationToken);
        read.ETag.ShouldBe(reply.ETag);
        read.ETag.ShouldNotBe(tag);
        read.Read<ChildPolicyResponse>().Shared[Monday].ShouldBe(120);
    }

    [Test]
    public async Task SRV_POL_02_PutPolicy_ReturnsPreconditionFailed_WhenTagIsStale()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await NewChild(cancellationToken);
        var stale = await ReadTag(childId, cancellationToken);
        var first = await Save(childId, stale, Body(120), cancellationToken);
        first.Require(HttpStatusCode.OK, "Saving a policy");

        // Act
        var reply = await Save(childId, stale, Body(90), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.PreconditionFailed);
        var read = await Get(Owner.Parent, ApiPaths.Policy(childId), cancellationToken);
        read.Read<ChildPolicyResponse>().Shared[Monday].ShouldBe(120);
    }

    [Test]
    public async Task SRV_POL_03_PutAccount_ResetsDeviceLimit_WhenAccountIsUnmappedAndMappedAgain()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await NewChild(cancellationToken);
        var paired = await Pair(Owner, "Laptop", cancellationToken);
        var accountId = await ReportOneAccount(paired, cancellationToken);
        await MapRequired(paired, accountId, childId, cancellationToken);
        await LimitDevice(childId, paired.DeviceId, cancellationToken);
        await MapRequired(paired, accountId, null, cancellationToken);

        // Act
        var reply = await Map(Owner, paired, accountId, childId, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
        var isReset = await BecomesUnlimited(childId, cancellationToken);
        isReset.ShouldBeTrue();
    }

    [Test]
    public async Task SRV_POL_04_GetPolicy_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await NewChild(cancellationToken);

        // Act
        var reply = await Get(OtherOwner.Parent, ApiPaths.Policy(childId), cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task SRV_POL_04_PutPolicy_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var childId = await NewChild(cancellationToken);
        var tag = await ReadTag(childId, cancellationToken);
        var token = await OtherOwner.Parent.AccessToken(cancellationToken);
        var request = new ApiRequest(HttpMethod.Put, ApiPaths.Policy(childId))
        {
            AccessToken = token,
            IfMatch = tag,
            Body = Body(10),
        };

        // Act
        var reply = await Api.Send(request, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    private static Dictionary<string, int?> Weekdays(int? everyDay) =>
        new[] { Monday, "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" }.ToDictionary(
            day => day,
            _ => everyDay
        );

    private static object Body(int shared, params (Guid DeviceId, int EveryDay)[] devices) =>
        new
        {
            shared = Weekdays(shared),
            devices = devices.Select(device => new
            {
                deviceId = device.DeviceId,
                limits = Weekdays(device.EveryDay),
            }),
        };

    private Task<Guid> NewChild(CancellationToken cancellationToken) =>
        FamilySetup.AddChild(Api, Owner, "Anna", cancellationToken);

    private async Task<string> ReadTag(Guid childId, CancellationToken cancellationToken)
    {
        var reply = await Get(Owner.Parent, ApiPaths.Policy(childId), cancellationToken);
        return reply.Require(HttpStatusCode.OK, "Reading a policy").ETag
            ?? throw new InvalidOperationException("The policy has no ETag.");
    }

    private async Task<ApiReply> Save(Guid childId, string tag, object body, CancellationToken cancellationToken)
    {
        var request = new ApiRequest(HttpMethod.Put, ApiPaths.Policy(childId))
        {
            AccessToken = await Owner.Parent.AccessToken(cancellationToken),
            IfMatch = tag,
            Body = body,
        };
        return await Api.Send(request, cancellationToken);
    }

    private async Task LimitDevice(Guid childId, Guid deviceId, CancellationToken cancellationToken)
    {
        var tag = await ReadTag(childId, cancellationToken);
        var reply = await Save(childId, tag, Body(120, (deviceId, 60)), cancellationToken);
        reply.Require(HttpStatusCode.OK, "Saving a device limit");
    }

    private async Task<Guid> ReportOneAccount(PairedPc paired, CancellationToken cancellationToken)
    {
        var reply = await Report(paired, [Account("S-1-5-21-1-2-3-1001", "Masha")], cancellationToken);
        reply.Require(HttpStatusCode.NoContent, "Reporting accounts");
        var accounts = await List(Owner, paired, cancellationToken);
        return accounts.Single().Id;
    }

    private async Task MapRequired(
        PairedPc paired,
        Guid accountId,
        Guid? childId,
        CancellationToken cancellationToken
    )
    {
        var reply = await Map(Owner, paired, accountId, childId, cancellationToken);
        reply.Require(HttpStatusCode.NoContent, "Mapping an account");
    }

    // An integration event resets the limit after the account is unmapped.
    private Task<bool> BecomesUnlimited(Guid childId, CancellationToken cancellationToken) =>
        Polling.Until(
            async token =>
            {
                var reply = await Get(Owner.Parent, ApiPaths.Policy(childId), token);
                var devices = reply.Require(HttpStatusCode.OK, "Reading a policy").Read<ChildPolicyResponse>().Devices;
                return devices.Single().Limits.Values.All(minutes => minutes is null);
            },
            TimeSpan.FromSeconds(15),
            TimeSpan.FromMilliseconds(500),
            cancellationToken
        );
}
