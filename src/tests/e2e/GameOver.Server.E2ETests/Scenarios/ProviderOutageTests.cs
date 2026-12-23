using System.Net;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Devices;
using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed class ProviderOutageTests : ApiTest
{
    private const int TimeoutMilliseconds = 420_000;

    private FamilyOwner? _owner;

    private FamilyOwner Owner => _owner ?? throw new InvalidOperationException("The family is not set up.");

    [OneTimeSetUp]
    public async Task SetUpFamily()
    {
        _owner = await NewOwner(TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    [CancelAfter(TimeoutMilliseconds)]
    public async Task SRV_PAIR_09_PostPairings_ReturnsServiceUnavailable_WhenProviderIsDown()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pc = NewPc();
        var pairing = await pc.Start(cancellationToken);
        await using var outage = await StopProvider(cancellationToken);

        // Act
        var reply = await FamilySetup.Confirm(Api, Owner, pairing.UserCode, "Laptop", cancellationToken);

        // Assert
        AssertUnavailable(reply, 2);
        var status = await PollStatus(pc, cancellationToken);
        status.Status.ShouldBe("pending");
    }

    [Test]
    [CancelAfter(TimeoutMilliseconds)]
    public async Task SRV_PAIR_09_PostPairings_ReturnsCreated_WhenProviderRecovers()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pc = NewPc();
        var pairing = await pc.Start(cancellationToken);
        await using var outage = await StopProvider(cancellationToken);
        await FailConfirmations(pairing.UserCode, [2], cancellationToken);
        await outage.End();

        // Act
        var reply = await FamilySetup.Confirm(Api, Owner, pairing.UserCode, "Laptop", cancellationToken);

        // Assert
        reply.Status.ShouldBe(HttpStatusCode.Created);
        var status = await PollStatus(pc, cancellationToken);
        status.Status.ShouldBe("paired");
    }

    [Test]
    [CancelAfter(TimeoutMilliseconds)]
    public async Task SRV_PAIR_09_PostPairings_EndsPairing_WhenProviderFailsThirdTime()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pc = NewPc();
        var pairing = await pc.Start(cancellationToken);
        await using var outage = await StopProvider(cancellationToken);
        await FailConfirmations(pairing.UserCode, [2, 1], cancellationToken);

        // Act
        var reply = await FamilySetup.Confirm(Api, Owner, pairing.UserCode, "Laptop", cancellationToken);

        // Assert
        AssertUnavailable(reply, 0);
        var status = await PollStatus(pc, cancellationToken);
        status.Status.ShouldBe("expired");
    }

    [Test]
    [CancelAfter(TimeoutMilliseconds)]
    public async Task SRV_PAIR_09_PostPairings_ReturnsCodeError_WhenAttemptsAreUsedUp()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var pairing = await NewPc().Start(cancellationToken);
        await using var outage = await StopProvider(cancellationToken);
        await FailConfirmations(pairing.UserCode, [2, 1, 0], cancellationToken);
        var unknown = await FamilySetup.Confirm(Api, Owner, UserCodes.NewUnknown(), "Laptop", cancellationToken);

        // Act
        var reply = await FamilySetup.Confirm(Api, Owner, pairing.UserCode, "Laptop", cancellationToken);

        // Assert
        AssertCodeError(reply);
        WithoutTraceId(reply).ShouldBe(WithoutTraceId(unknown));
    }

    private static void AssertUnavailable(ApiReply reply, int remainingAttempts)
    {
        reply.Status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        reply.Json.GetProperty("remainingAttempts").GetInt32().ShouldBe(remainingAttempts);
    }

    // Without the provider a parent cannot renew a token, and the API can serve only a token whose userinfo it cached.
    private async Task<ProviderOutage> StopProvider(CancellationToken cancellationToken)
    {
        var token = await Owner.Parent.RenewAccessToken(cancellationToken);
        var reply = await Api.Get(ApiPaths.Families, token, cancellationToken);
        reply.Require(HttpStatusCode.OK, "Reading the families");
        return await E2EStack.StopProvider(cancellationToken);
    }

    private async Task FailConfirmations(string userCode, int[] remainingAttempts, CancellationToken cancellationToken)
    {
        foreach (var remaining in remainingAttempts)
        {
            var reply = await FamilySetup.Confirm(Api, Owner, userCode, "Laptop", cancellationToken);
            AssertUnavailable(reply, remaining);
        }
    }
}
