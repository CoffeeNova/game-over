namespace GameOver.Web.Host.SignIn;

// Where the browser ends after a sign-in or sign-out. The panel reads the query to show a message.
internal static class PanelPages
{
    public const string Root = "/";
    public const string SignInFailed = "/?signIn=failed";

    // The parent may still be signed in at the provider.
    public const string SignOutIncomplete = "/?signOut=incomplete";
}
