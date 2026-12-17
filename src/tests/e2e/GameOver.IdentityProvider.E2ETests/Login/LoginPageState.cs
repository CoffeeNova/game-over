namespace GameOver.IdentityProvider.E2ETests.Login;

internal sealed record LoginPageState(string Path, string? ErrorText, IReadOnlyList<string> VisibleTestIds);
