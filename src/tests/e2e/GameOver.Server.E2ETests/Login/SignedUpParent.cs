namespace GameOver.Server.E2ETests.Login;

internal sealed record SignedUpParent(string Email, string AccessToken)
{
    // Holds an access token and an email.
    public override string ToString() => nameof(SignedUpParent);
}
