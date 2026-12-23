using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Devices;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed partial class PairingTests : ApiTest
{
    private static readonly TimeSpan _clockTolerance = TimeSpan.FromMinutes(1);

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
    public async Task SRV_PAIR_01_PostPairingRequests_ReturnsCodeAndExpiry_WhenKeyIsValid()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pc = NewPc("1.2.3");

        // Act
        var reply = await pc.SendStart(cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Created);
        var pairing = reply.Read<PairingRequestResponse>();
        pairing.PairingId.ShouldNotBe(Guid.Empty);
        UserCodePattern().IsMatch(pairing.UserCode).ShouldBeTrue("the code has the display format");
        pairing.ExpiresAt.ShouldBe(DateTimeOffset.UtcNow.AddMinutes(10), _clockTolerance);
        pairing.Interval.ShouldBe(5);
    }

    [Test]
    public async Task SRV_PAIR_01_GetPairingRequest_ReturnsPending_WhenNotConfirmed()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pc = NewPc();
        var pairing = await pc.Start(cancellationToken);

        // Act
        var reply = await pc.Poll(cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        var status = reply.Read<PairingStatusResponse>();
        status.Status.ShouldBe("pending");
        status.ExpiresAt.ShouldNotBeNull().ShouldBe(pairing.ExpiresAt, TimeSpan.FromSeconds(1));
        status.Interval.ShouldBe(5);
        reply.FieldNames.ShouldNotContain("identity");
    }

    [Test]
    [CancelAfter(900_000)]
    public async Task SRV_PAIR_02_GetPairingRequest_ReturnsExpired_WhenTenMinutesPassed()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var expired = E2EStack.UnconfirmedPairing;
        await expired.WaitUntilExpired(cancellationToken);

        // Act
        var reply = await expired.Pc.Poll(cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        reply.Read<PairingStatusResponse>().Status.ShouldBe("expired");
        reply.FieldNames.ShouldNotContain("identity");
    }

    [Test]
    public async Task SRV_PAIR_04_GetPairingRequest_ReturnsIdentity_WhenConfirmed()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await Pair(Owner, "Laptop", cancellationToken);

        // Act
        var reply = await paired.Pc.Poll(cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        reply.Read<PairingStatusResponse>().Status.ShouldBe("paired");
        var fields = reply.Json.GetProperty("identity").EnumerateObject().ToArray();
        fields
            .Select(field => field.Name)
            .ShouldBe(
                ["deviceId", "subject", "keyId", "tokenEndpoint", "assertionAudience", "scopes"],
                ignoreOrder: true
            );
        fields.Where(field => IsEmpty(field.Value)).Select(field => field.Name).ShouldBeEmpty();
    }

    [Test]
    public async Task SRV_PAIR_05_GetDevicesMe_ReturnsOwnRecord_WhenDeviceIsPaired()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await Pair(Owner, "Laptop", cancellationToken);
        var token = await paired.Pc.AccessToken(cancellationToken);

        // Act
        var reply = await Api.Get(ApiPaths.CurrentDevice, token, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        reply.Read<DeviceResponse>().Id.ShouldBe(paired.DeviceId);
    }

    [Test]
    public async Task SRV_PAIR_05_PutDevicesMeClient_ReplacesVersions_WhenVersionsAreValid()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await Pair(Owner, "Laptop", cancellationToken);
        var token = await paired.Pc.AccessToken(cancellationToken);
        var body = new { osVersion = "Windows 11 26H2", clientVersion = "2.0" };

        // Act
        var reply = await Api.Put(ApiPaths.CurrentDeviceClient, token, body, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
        var read = await Api.Get(ApiPaths.CurrentDevice, token, cancellationToken);
        var device = read.Read<DeviceResponse>();
        device.OsVersion.ShouldBe("Windows 11 26H2");
        device.ClientVersion.ShouldBe("2.0");
    }

    [Test]
    public async Task SRV_PAIR_06_PostPreview_ReturnsReportedVersions_WhenCodeIsLowercaseWithSpace()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pc = NewPc("1.2.3");
        var pairing = await pc.Start(cancellationToken);
        var typedCode = pairing.UserCode.ToLowerInvariant().Replace('-', ' ');

        // Act
        var reply = await FamilySetup.Preview(Api, Owner, typedCode, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        var preview = reply.Read<PairingPreviewResponse>();
        preview.OsVersion.ShouldBe("Windows 11");
        preview.ClientVersion.ShouldBe("1.2.3");
        preview.StartedAt.ShouldBe(DateTimeOffset.UtcNow, _clockTolerance);
        var status = await PollStatus(pc, cancellationToken);
        status.Status.ShouldBe("pending");
    }

    [Test]
    public async Task SRV_PAIR_06_PostPreview_ReturnsCodeError_WhenCodeIsUnknown()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;

        // Act
        var reply = await FamilySetup.Preview(Api, Owner, UserCodes.NewUnknown(), cancellationToken);

        // Assert
        AssertCodeError(reply);
    }

    [Test]
    public async Task SRV_PAIR_07_PostPairings_CreatesDevice_WhenCodeIsValid()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pc = NewPc("1.2.3");
        var pairing = await pc.Start(cancellationToken);

        // Act
        var reply = await FamilySetup.Confirm(Api, Owner, pairing.UserCode, "Laptop", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Created);
        var device = reply.Read<DeviceResponse>();
        device.Id.ShouldNotBe(Guid.Empty);
        device.Name.ShouldBe("Laptop");
        device.Platform.ShouldBe("Windows");
        device.OsVersion.ShouldBe("Windows 11");
        device.ClientVersion.ShouldBe("1.2.3");
        device.CreatedAt.ShouldBe(DateTimeOffset.UtcNow, _clockTolerance);
        var status = await PollStatus(pc, cancellationToken);
        status.Status.ShouldBe("paired");
    }

    [Test]
    public async Task SRV_PAIR_07_PostPairings_ReturnsSameDevice_WhenSameParentRepeats()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pairing = await NewPc().Start(cancellationToken);
        var first = await FamilySetup.Confirm(Api, Owner, pairing.UserCode, "Laptop", cancellationToken);
        var device = first.Require(HttpStatusCode.Created, "Confirming a pairing").Read<DeviceResponse>();

        // Act
        var reply = await FamilySetup.Confirm(Api, Owner, pairing.UserCode, "Laptop", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Created);
        reply.Read<DeviceResponse>().Id.ShouldBe(device.Id);
        var list = await Get(Owner.Parent, ApiPaths.FamilyDevices(Owner.FamilyId), cancellationToken);
        list.Status.ShouldBe(HttpStatusCode.OK);
        list.Read<DeviceResponse[]>().Count(item => item.Id == device.Id).ShouldBe(1);
    }

    [Test]
    public async Task SRV_PAIR_07_PostPairings_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pc = NewPc();
        var pairing = await pc.Start(cancellationToken);
        var intruder = OtherOwner with { FamilyId = Owner.FamilyId };

        // Act
        var reply = await FamilySetup.Confirm(Api, intruder, pairing.UserCode, "Laptop", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NotFound);
        var status = await PollStatus(pc, cancellationToken);
        status.Status.ShouldBe("pending");
    }

    [Test]
    [CancelAfter(900_000)]
    public async Task SRV_PAIR_08_PostPairings_ReturnsSameError_WhenCodeIsUnusable()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var expired = E2EStack.UnconfirmedPairing;
        await expired.WaitUntilExpired(cancellationToken);
        var confirmed = await NewPc().Start(cancellationToken);
        var other = await FamilySetup.Confirm(Api, OtherOwner, confirmed.UserCode, "Laptop", cancellationToken);
        other.Require(HttpStatusCode.Created, "Confirming a pairing");
        string[] codes = [UserCodes.NewUnknown(), expired.Pairing.UserCode, confirmed.UserCode, "ABC"];

        // Act
        List<ApiReply> replies = [];
        foreach (var code in codes)
            replies.Add(await FamilySetup.Confirm(Api, Owner, code, "Laptop", cancellationToken));

        // Assert
        replies.ForEach(AssertCodeError);
        replies.Select(WithoutTraceId).Distinct().ShouldHaveSingleItem();
    }

    [GeneratedRegex($"^[{UserCodes.Alphabet}]{{4}}-[{UserCodes.Alphabet}]{{4}}$")]
    private static partial Regex UserCodePattern();

    private static void AssertCodeError(ApiReply reply)
    {
        reply.Status.ShouldBe(HttpStatusCode.BadRequest);
        reply.Json.GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(["userCode"]);
    }

    private static string WithoutTraceId(ApiReply reply)
    {
        var body = JsonNode.Parse(reply.Content)!.AsObject();
        body.Remove("traceId");
        return body.ToJsonString();
    }

    private static bool IsEmpty(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array ? value.GetArrayLength() == 0 : string.IsNullOrEmpty(value.GetString());
}
