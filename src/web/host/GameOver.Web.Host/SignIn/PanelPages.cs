using GameOver.Shared.Contracts.Panel;

namespace GameOver.Web.Host.SignIn;

internal static class PanelPages
{
    public const string Root = "/";
    public const string SignInFailed = $"/?{SignInQuery.Name}={SignInQuery.Failed}";
    public const string SignOutIncomplete = $"/?{SignOutQuery.Name}={SignOutQuery.Incomplete}";
}
