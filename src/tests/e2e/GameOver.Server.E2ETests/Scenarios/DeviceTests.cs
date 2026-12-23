using System.Net;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed class DeviceTests : ApiTest
{
    private FamilyOwner? _owner;

    private FamilyOwner Owner => _owner ?? throw new InvalidOperationException("The family is not set up.");

    [OneTimeSetUp]
    public async Task SetUpFamily()
    {
        _owner = await NewOwner(TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task SRV_DEV_01_GetDevicesMe_ReturnsOwnRecord_WhenFamilyHasTwoDevices()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var first = await Pair(Owner, "Laptop", cancellationToken);
        var second = await Pair(Owner, "Desktop", cancellationToken);

        // Act
        var firstRecord = await GetRecord(first, cancellationToken);
        var secondRecord = await GetRecord(second, cancellationToken);

        // Assert
        firstRecord.Id.ShouldBe(first.DeviceId);
        firstRecord.Name.ShouldBe("Laptop");
        firstRecord.Platform.ShouldBe("Windows");
        firstRecord.OsVersion.ShouldBe("Windows 11");
        firstRecord.ClientVersion.ShouldBe("1.0");
        firstRecord.CreatedAt.ShouldBe(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(2));
        secondRecord.Id.ShouldBe(second.DeviceId);
    }

    [Test]
    public async Task SRV_DEV_01_PutDevicesMeClient_ChangesOnlyOwnVersions_WhenFamilyHasTwoDevices()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var first = await Pair(Owner, "Laptop", cancellationToken);
        var second = await Pair(Owner, "Desktop", cancellationToken);

        // Act
        var reply = await Report(first, "Windows 11", "2.0", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
        var firstRecord = await GetRecord(first, cancellationToken);
        firstRecord.ClientVersion.ShouldBe("2.0");
        var secondRecord = await GetRecord(second, cancellationToken);
        secondRecord.ClientVersion.ShouldBe("1.0");
    }

    [Test]
    public async Task SRV_DEV_02_PutDevicesMeClient_ReturnsBadRequest_WhenOsVersionIsBlank()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await Pair(Owner, "Laptop", cancellationToken);

        // Act
        var reply = await Report(paired, " ", "2.0", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.BadRequest);
        await AssertVersionsUnchanged(paired, cancellationToken);
    }

    [Test]
    public async Task SRV_DEV_02_GetDevicesMe_ReturnsUnauthorized_WhenCallerIsParent()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var token = await Owner.Parent.AccessToken(cancellationToken);

        // Act
        var reply = await Api.Get(ApiPaths.CurrentDevice, token, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task SRV_DEV_02_PutDevicesMeClient_ReturnsUnauthorized_WhenCallerIsParent()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await Pair(Owner, "Laptop", cancellationToken);
        var token = await Owner.Parent.AccessToken(cancellationToken);
        var body = Versions("Windows 11", "2.0");

        // Act
        var reply = await Api.Put(ApiPaths.CurrentDeviceClient, token, body, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Unauthorized);
        await AssertVersionsUnchanged(paired, cancellationToken);
    }

    [Test]
    public async Task SRV_DEV_03_PutDevicesMeClient_ReturnsTooManyRequests_WhenReportIsSeventhInMinute()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var paired = await Pair(Owner, "Laptop", cancellationToken);
        await UseReportLimit(paired, cancellationToken);

        // Act
        var reply = await Report(paired, "Windows 11", "2.0", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.TooManyRequests);
        reply.HasRetryAfter.ShouldBeTrue();
    }

    [Test]
    public async Task SRV_DEV_03_PutDevicesMeClient_ReturnsNoContent_WhenAnotherDeviceIsLimited()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var limited = await Pair(Owner, "Laptop", cancellationToken);
        var other = await Pair(Owner, "Desktop", cancellationToken);
        await UseReportLimit(limited, cancellationToken);
        var refused = await Report(limited, "Windows 11", "2.0", cancellationToken);
        refused.Status.ShouldBe(HttpStatusCode.TooManyRequests);

        // Act
        var reply = await Report(other, "Windows 11", "2.0", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.NoContent);
    }

    private static object Versions(string osVersion, string clientVersion) => new { osVersion, clientVersion };

    private static async Task<DeviceResponse> GetRecord(PairedPc paired, CancellationToken cancellationToken)
    {
        var token = await paired.Pc.AccessToken(cancellationToken);
        var reply = await Api.Get(ApiPaths.CurrentDevice, token, cancellationToken);
        reply.Status.ShouldBe(HttpStatusCode.OK);
        return reply.Read<DeviceResponse>();
    }

    private static async Task<ApiReply> Report(
        PairedPc paired,
        string osVersion,
        string clientVersion,
        CancellationToken cancellationToken
    )
    {
        var token = await paired.Pc.AccessToken(cancellationToken);
        var body = Versions(osVersion, clientVersion);
        return await Api.Put(ApiPaths.CurrentDeviceClient, token, body, cancellationToken);
    }

    private static async Task UseReportLimit(PairedPc paired, CancellationToken cancellationToken)
    {
        for (var report = 0; report < 6; report++)
        {
            var reply = await Report(paired, "Windows 11", "1.0", cancellationToken);
            reply.Status.ShouldBe(HttpStatusCode.NoContent);
        }
    }

    private static async Task AssertVersionsUnchanged(PairedPc paired, CancellationToken cancellationToken)
    {
        var record = await GetRecord(paired, cancellationToken);
        record.OsVersion.ShouldBe("Windows 11");
        record.ClientVersion.ShouldBe("1.0");
    }
}
