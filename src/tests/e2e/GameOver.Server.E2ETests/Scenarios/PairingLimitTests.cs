using System.Net;
using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Devices;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed class PairingLimitTests : ApiTest
{
    private FamilyOwner? _limitedOwner;
    private FamilyOwner? _otherOwner;

    private FamilyOwner LimitedOwner =>
        _limitedOwner ?? throw new InvalidOperationException("The limited family is not set up.");
    private FamilyOwner OtherOwner =>
        _otherOwner ?? throw new InvalidOperationException("The other family is not set up.");

    [OneTimeSetUp]
    public async Task UseUpAttempts()
    {
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        _limitedOwner = await NewOwner(cancellationToken);
        _otherOwner = await NewOwner(cancellationToken);
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var code = UserCodes.NewUnknown();
            var reply = await FamilySetup.Confirm(Api, LimitedOwner, code, "Laptop", cancellationToken);
            reply.Status.ShouldBe(HttpStatusCode.BadRequest);
        }
    }

    [Test]
    public async Task SRV_PAIR_03_PostPairingRequests_ReturnsTooManyRequests_WhenStartIsTwentyFirstFromNetwork()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pc = NewPc();
        for (var start = 0; start < 20; start++)
        {
            var accepted = await pc.SendStart(cancellationToken);
            accepted.Status.ShouldBe(HttpStatusCode.Created);
        }

        // Act
        var reply = await pc.SendStart(cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.TooManyRequests);
        reply.HasRetryAfter.ShouldBeTrue();
    }

    [Test]
    public async Task SRV_PAIR_10_PostPairings_ReturnsTooManyRequests_WhenTenAttemptsFailed()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pc = NewPc();
        var pairing = await pc.Start(cancellationToken);

        // Act
        var reply = await FamilySetup.Confirm(Api, LimitedOwner, pairing.UserCode, "Laptop", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.TooManyRequests);
        reply.HasRetryAfter.ShouldBeTrue();
        var status = await PollStatus(pc, cancellationToken);
        status.Status.ShouldBe("pending");
    }

    [Test]
    public async Task SRV_PAIR_10_PostPreview_ReturnsVersions_WhenAnotherParentIsLimited()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pairing = await NewPc("1.2.3").Start(cancellationToken);

        // Act
        var reply = await FamilySetup.Preview(Api, OtherOwner, pairing.UserCode, cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.OK);
        reply.Read<PairingPreviewResponse>().ClientVersion.ShouldBe("1.2.3");
    }
}
