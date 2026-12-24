namespace GameOver.Server.E2ETests.Scenarios;

public abstract class FamilyApiTest : ApiTest
{
    private FamilyOwner? _owner;

    [OneTimeSetUp]
    public async Task SetUpFamily()
    {
        _owner = await NewOwner(TestContext.CurrentContext.CancellationToken);
    }

    private protected FamilyOwner Owner => _owner ?? throw new InvalidOperationException("The family is not set up.");
}
