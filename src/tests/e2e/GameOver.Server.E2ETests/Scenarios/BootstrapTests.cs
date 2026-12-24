using GameOver.Server.E2ETests.Provider;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed class BootstrapTests : ApiTest
{
    [Test]
    public async Task SRV_IDP_04_Apply_ChangesNothing_WhenBootstrapWasApplied()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        await Bootstrap.Apply(cancellationToken);
        var before = UserSecretsSnapshot.Read();

        // Act
        var output = await Bootstrap.Apply(cancellationToken);

        // Assert
        output.ShouldNotBeNullOrWhiteSpace();
        BootstrapOutput.FindChanges(output).ShouldBeEmpty();
        await AssertOneOfEachObject(cancellationToken);
        AssertSecretsKept(before, UserSecretsSnapshot.Read());
    }

    private static async Task AssertOneOfEachObject(CancellationToken cancellationToken)
    {
        var admin = await E2EStack.Admin(cancellationToken);
        var objects = await admin.CountBootstrapObjects(cancellationToken);
        objects.ShouldBe(new ProviderObjects(1, 1, 1, 1, 1));
    }

    private static void AssertSecretsKept(UserSecretsSnapshot before, UserSecretsSnapshot after)
    {
        before.FindChangedKeys(after).ShouldBeEmpty();
        var isSameClient = after.Get("IdentityProvider:ParentClientId") == after.Get("Oidc:ClientId");
        isSameClient.ShouldBeTrue("the API and the web panel use the same client");
    }
}
