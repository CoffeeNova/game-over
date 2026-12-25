namespace GameOver.Server.E2ETests.Scenarios;

public abstract class TwoFamiliesApiTest : FamilyApiTest
{
    private FamilyOwner? _otherOwner;

    [OneTimeSetUp]
    public async Task SetUpOtherFamily()
    {
        _otherOwner = await NewOwner(TestContext.CurrentContext.CancellationToken);
    }

    private protected FamilyOwner OtherOwner =>
        _otherOwner ?? throw new InvalidOperationException("The other family is not set up.");
}
