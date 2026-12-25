using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GameOver.Devices.Domain.Accounts;
using GameOver.Host.IntegrationTests.Devices;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Devices;
using GameOver.Policies.Domain.Limits;

namespace GameOver.Host.IntegrationTests.Policies;

public sealed class PutPolicyTests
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
    public async Task PutPolicy_StoresNewVersion_WhenTagIsCurrent()
    {
        // Arrange
        var child = await CreateChild();
        var deviceId = await LinkDevice(child);
        var body = PolicyApi.Body(120, (deviceId, 60));
        var before = await ReadTag(child);

        // Act
        using var response = await Put(child, before, body.DeepClone().AsObject());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = await FamilyApi.Read<JsonObject>(response);
        JsonNode.DeepEquals(saved, body).ShouldBeTrue(saved.ToJsonString());
        using var read = await _host.Send(PolicyApi.Get(child.ChildId), child.Owner.Token);
        var stored = await FamilyApi.Read<JsonObject>(read);
        JsonNode.DeepEquals(stored, body).ShouldBeTrue(stored.ToJsonString());
        var tag = response.Headers.ETag.ShouldNotBeNull().Tag;
        tag.ShouldBe(read.Headers.ETag.ShouldNotBeNull().Tag);
        tag.ShouldNotBe(before);
    }

    [Test]
    public async Task PutPolicy_KeepsEveryVersion_WhenPolicyIsSavedTwice()
    {
        // Arrange
        var child = await CreateChild();
        using var first = await Put(child, await ReadTag(child), PolicyApi.Body(120));

        // Act
        using var second = await Put(child, await ReadTag(child), PolicyApi.Body(90));

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        var versions = await Versions(child);
        versions.Select(version => version.Shared.For(DayOfWeek.Monday)).ShouldBe([120, 90]);
        versions.ShouldAllBe(version => version.ChangedBy == child.Owner.ParentId);
        versions.ShouldAllBe(version => version.Reason == PolicyChangeReason.ParentEdit);
    }

    [Test]
    public async Task PutPolicy_StoresSharedLimit_WhenChildHasNoDevice()
    {
        // Arrange
        var child = await CreateChild();

        // Act
        using var response = await Put(child, await ReadTag(child), PolicyApi.Body(45));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var versions = await Versions(child);
        versions.ShouldHaveSingleItem().Shared.For(DayOfWeek.Sunday).ShouldBe(45);
    }

    [Test]
    public async Task PutPolicy_ReturnsOk_WhenCallerIsAdmin()
    {
        // Arrange
        var child = await CreateChild();
        var admin = await _host.CreateMemberParent(child.FamilyId);

        // Act
        using var response = await _host.Send(
            PolicyApi.Put(child.ChildId, await ReadTag(child), PolicyApi.Body(45)),
            admin.Token
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task PutPolicy_ReturnsPreconditionFailed_WhenDeviceWasLinkedSinceRead()
    {
        // Arrange
        var child = await CreateChild();
        var tag = await ReadTag(child);
        await LinkDevice(child);

        // Act
        using var response = await Put(child, tag, PolicyApi.Body(45));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        var versions = await Versions(child);
        versions.ShouldBeEmpty();
    }

    [Test]
    public async Task PutPolicy_ReturnsPreconditionRequired_WhenIfMatchIsMissing()
    {
        // Arrange
        var child = await CreateChild();

        // Act
        using var response = await Put(child, ifMatch: null, PolicyApi.Body(45));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
    }

    [Test]
    public async Task PutPolicy_ReturnsBadRequest_WhenIfMatchIsStar()
    {
        // Arrange
        var child = await CreateChild();

        // Act
        using var response = await Put(child, "*", PolicyApi.Body(45));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var versions = await Versions(child);
        versions.ShouldBeEmpty();
    }

    [TestCase(Defect.LimitOutOfRange, TestName = "PutPolicy_ReturnsBadRequest_WhenLimitIsOutOfRange")]
    [TestCase(Defect.MissingWeekday, TestName = "PutPolicy_ReturnsBadRequest_WhenWeekdayIsMissing")]
    [TestCase(Defect.NullDevice, TestName = "PutPolicy_ReturnsBadRequest_WhenDeviceEntryIsNull")]
    public async Task PutPolicy_ReturnsBadRequest_WhenBodyIsInvalid(Defect defect)
    {
        // Arrange
        var child = await CreateChild();
        var deviceId = await LinkDevice(child);
        var body = Broken(PolicyApi.Body(45, (deviceId, 60)), defect);

        // Act
        using var response = await Put(child, await ReadTag(child), body);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var versions = await Versions(child);
        versions.ShouldBeEmpty();
    }

    [Test]
    public async Task PutPolicy_ReturnsBadRequest_WhenDeviceIsOfOtherFamily()
    {
        // Arrange
        var child = await CreateChild();
        var foreign = await RegisteredDevices.CreateAndSave(_host.Factory.Services, Guid.NewGuid());
        var tag = await ReadTag(child);

        // Act
        var foreignBody = await BadRequestBody(child, tag, PolicyApi.Body(45, (foreign.Id, 60)));
        var unknownBody = await BadRequestBody(child, tag, PolicyApi.Body(45, (Guid.NewGuid(), 60)));

        // Assert
        foreignBody.ShouldBe(unknownBody);
    }

    [Test]
    public async Task PutPolicy_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var child = await CreateChild();
        var tag = await ReadTag(child);

        // Act and Assert
        await _host.AssertNotFoundForOtherFamilyParent(() => PolicyApi.Put(child.ChildId, tag, PolicyApi.Body(45)));
        var versions = await Versions(child);
        versions.ShouldBeEmpty();
    }

    [Test]
    public async Task PutPolicy_StoresChildsFamily_WhenParentHasTwoFamilies()
    {
        // Arrange
        var child = await CreateChild();
        var (_, otherFamilyId) = await FamilyApi.CreateFamily(_host);
        await FamilyMemberDatabase.Add(
            _host.Database.ConnectionString,
            otherFamilyId,
            child.Owner.ParentId,
            Cancellation
        );

        // Act
        using var response = await Put(child, await ReadTag(child), PolicyApi.Body(45));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var stored = await StoredPolicies.Find(_host.Factory.Services, child.FamilyId, child.ChildId);
        stored.ShouldNotBeNull().FamilyId.ShouldBe(child.FamilyId);
    }

    [Test]
    public async Task PutPolicy_ReturnsUnauthorized_WhenCallerIsDevice()
    {
        // Arrange
        var child = await CreateChild();
        var device = await RegisteredDevices.Register(_host, child.FamilyId);

        // Act
        using var response = await _host.Send(
            PolicyApi.Put(child.ChildId, "\"0.a\"", PolicyApi.Body(45)),
            device.Token
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PutPolicy_ReturnsUnauthorized_WhenNoToken()
    {
        // Arrange
        using var request = PolicyApi.Put(Guid.NewGuid(), "\"0.a\"", PolicyApi.Body(45));

        // Act
        using var response = await _host.Client.SendAsync(request, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PutPolicy_ReturnsForbidden_WhenParentHasNoAccount()
    {
        // Arrange
        var token = _host.Issuer.Issue(Guid.NewGuid().ToString());
        var request = PolicyApi.Put(Guid.NewGuid(), "\"0.a\"", PolicyApi.Body(45));

        // Act
        using var response = await _host.Send(request, token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task PutPolicy_LogsOnlyIdsAndVersion_WhenPolicyIsSaved()
    {
        // Arrange
        var child = await CreateChild();
        var tag = await ReadTag(child);
        _host.ClearLogs();

        // Act
        using var response = await Put(child, tag, PolicyApi.Body(1237));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var texts = _host.LogTexts();
        // Not part of an ID or of a longer number.
        texts.ShouldNotContain(text => Regex.IsMatch(text, "(?<![0-9a-f.])1237(?![0-9a-f])"));
        texts.ShouldContain(text => text.Contains(child.ChildId.ToString(), StringComparison.Ordinal));
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static JsonObject Broken(JsonObject body, Defect defect)
    {
        var devices = body["devices"]!.AsArray();
        if (defect is Defect.LimitOutOfRange)
            devices[0]!["limits"]!["monday"] = 1441;
        if (defect is Defect.MissingWeekday)
            body["shared"]!.AsObject().Remove("sunday");
        if (defect is Defect.NullDevice)
            devices.Add((JsonNode?)null);
        return body;
    }

    private async Task<PolicyChild> CreateChild()
    {
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var child = await FamilyApi.CreateChild(_host, owner, familyId);
        return new PolicyChild(owner, familyId, child.Id);
    }

    // Links a new PC to the child through the Devices API.
    private async Task<Guid> LinkDevice(PolicyChild child)
    {
        var device = await RegisteredDevices.CreateAndSave(_host.Factory.Services, child.FamilyId);
        DeviceAccount account = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1001");
        await StoredAccounts.Save(_host.Factory.Services, account);
        var path = $"{AccountApi.AccountsPath(device.Id)}/{account.Id}";
        var request = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = JsonContent.Create(new { childId = child.ChildId }),
        };
        using var response = await _host.Send(request, child.Owner.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return device.Id;
    }

    private async Task<string> ReadTag(PolicyChild child)
    {
        using var response = await _host.Send(PolicyApi.Get(child.ChildId), child.Owner.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return response.Headers.ETag.ShouldNotBeNull().Tag;
    }

    private Task<HttpResponseMessage> Put(PolicyChild child, string? ifMatch, JsonObject body) =>
        _host.Send(PolicyApi.Put(child.ChildId, ifMatch, body), child.Owner.Token);

    private async Task<string> BadRequestBody(PolicyChild child, string tag, JsonObject body)
    {
        using var response = await Put(child, tag, body);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await FamilyApi.Read<JsonObject>(response);
        problem.Remove("traceId");
        return problem.ToJsonString();
    }

    private Task<IReadOnlyList<ChildPolicyVersion>> Versions(PolicyChild child) =>
        StoredPolicies.Versions(_host.Factory.Services, child.FamilyId, child.ChildId);

    public enum Defect
    {
        LimitOutOfRange,
        MissingWeekday,
        NullDevice,
    }

    private sealed record PolicyChild(TestParent Owner, Guid FamilyId, Guid ChildId);
}
