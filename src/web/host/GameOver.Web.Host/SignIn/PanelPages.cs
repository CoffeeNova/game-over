using GameOver.Shared.Contracts.Panel;

namespace GameOver.Web.Host.SignIn;

internal static class PanelPages
{
    public const string Root = "/";
    public const string SignInFailed = $"/?{PanelQuery.SignIn}={PanelQuery.SignInFailed}";
    public const string SignOutIncomplete = $"/?{PanelQuery.SignOut}={PanelQuery.SignOutIncomplete}";
}
