namespace GameOver.Shared.Contracts.Panel;

// The host adds these to the panel's address after a sign-in or sign-out that did not finish.
public static class PanelQuery
{
    public const string SignIn = "signIn";
    public const string SignInFailed = "failed";
    public const string SignOut = "signOut";
    public const string SignOutIncomplete = "incomplete";
}
