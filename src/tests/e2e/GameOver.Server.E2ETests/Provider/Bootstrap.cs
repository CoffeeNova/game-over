using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Provider;

internal static class Bootstrap
{
    public static Task<string> Apply(CancellationToken cancellationToken) =>
        ProcessRunner.Run(
            "dotnet",
            ["run", "../deploy/compose/scripts/zitadel-bootstrap.cs", "--", "apply"],
            RepositoryPaths.Workspace,
            cancellationToken
        );
}
