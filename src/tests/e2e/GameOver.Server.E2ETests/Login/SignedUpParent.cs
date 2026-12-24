namespace GameOver.Server.E2ETests.Login;

internal sealed record SignedUpParent(string Email, string AccessToken)
{
    public override string ToString() => nameof(SignedUpParent);
}
