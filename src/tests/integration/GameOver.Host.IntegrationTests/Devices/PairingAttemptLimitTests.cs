using System.Net;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class PairingAttemptLimitTests
{
    private const int ParentFailureLimit = 10;

    private PairingTestHost _host = null!;

    [OneTimeSetUp]
    public async Task SetUp() => _host = PairingApi.UseVerifiedParents(await PairingTestHost.Create());

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PostPairings_ReturnsTooManyRequests_WhenParentFailedTenTimes()
    {
        // Arrange
        var (parent, familyId) = await FamilyApi.CreateFamily(_host);
        var (other, otherFamilyId) = await FamilyApi.CreateFamily(_host);
        await Fail(parent, familyId, ParentFailureLimit);

        // Act
        using var refused = await PairingApi.Confirm(_host, parent, familyId, PairingApi.UnknownCode);
        using var preview = await PairingApi.Preview(_host, parent, familyId, PairingApi.UnknownCode);
        using var served = await PairingApi.Confirm(_host, other, otherFamilyId, PairingApi.UnknownCode);

        // Assert
        PairingTestHost.AssertRateLimit(refused);
        PairingTestHost.AssertRateLimit(preview);
        served.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task PostPairings_ServesOtherParents_WhenOneParentIsRefused()
    {
        // Arrange
        // Every test request comes from one address: a network partition would refuse the other parents too.
        var refused = new List<(TestParent Parent, Guid FamilyId)>();
        for (var index = 0; index < 3; index++)
        {
            var (parent, familyId) = await FamilyApi.CreateFamily(_host);
            await Fail(parent, familyId, ParentFailureLimit);
            refused.Add((parent, familyId));
        }

        var (fourth, fourthFamilyId) = await FamilyApi.CreateFamily(_host);

        // Act
        using var response = await PairingApi.Confirm(_host, fourth, fourthFamilyId, PairingApi.UnknownCode);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        refused.Count.ShouldBe(3);
    }

    [Test]
    public async Task PostPairings_DoesNotCount_WhenNameIsInvalidOrConfirmSucceeds()
    {
        // Arrange
        var (parent, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);

        // Act
        for (var attempt = 0; attempt < ParentFailureLimit + 2; attempt++)
        {
            using var invalidName = await PairingApi.Confirm(_host, parent, familyId, pairing.Code, name: "PC​");
            invalidName.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        for (var attempt = 0; attempt < ParentFailureLimit + 2; attempt++)
        {
            using var success = await PairingApi.Confirm(_host, parent, familyId, pairing.Code);
            success.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        // Assert
        using var unknown = await PairingApi.Confirm(_host, parent, familyId, PairingApi.UnknownCode);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task PostPairings_DoesNotReadCode_WhenRefused()
    {
        // Arrange
        var (parent, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        await Fail(parent, familyId, ParentFailureLimit);

        // Act
        using var response = await PairingApi.Confirm(_host, parent, familyId, pairing.Code);

        // Assert
        PairingTestHost.AssertRateLimit(response);
        var stored = await PairingApi.Stored(_host, pairing.Id);
        stored.DeviceId.ShouldBeNull();
        var status = await PairingApi.PollStatus(_host, pairing.Id);
        status.ShouldBe("pending");
    }

    [Test]
    public async Task PostPreview_ReturnsTooManyRequests_WhenParentHasRequestInFlight()
    {
        // Arrange
        var (parent, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        var provider = PairingApi.Provider(_host);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        provider.BeforeCreate = async _ =>
        {
            entered.SetResult();
            await release.Task;
        };
        var confirm = PairingApi.Confirm(_host, parent, familyId, pairing.Code);
        await entered.Task;

        // Act
        using var preview = await PairingApi.Preview(_host, parent, familyId, pairing.Code);
        release.SetResult();
        using var confirmed = await confirm;
        provider.BeforeCreate = null;

        // Assert
        preview.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        preview.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldBe(TimeSpan.FromSeconds(1));
        confirmed.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    private async Task Fail(TestParent parent, Guid familyId, int count)
    {
        for (var attempt = 0; attempt < count; attempt++)
        {
            using var response = await PairingApi.Confirm(_host, parent, familyId, PairingApi.UnknownCode);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }
    }
}
