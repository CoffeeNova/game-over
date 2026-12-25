namespace GameOver.Server.E2ETests.Stack;

internal static class ComposeStack
{
    private static readonly string[] _files =
    [
        "-f",
        "deploy/compose/docker-compose.dev.yml",
        "-f",
        "deploy/compose/docker-compose.e2e.yml",
    ];

    public static Task Stop(string service, CancellationToken cancellationToken) =>
        Compose(["stop", service], cancellationToken);

    public static Task Start(string service, CancellationToken cancellationToken) =>
        Compose(["start", service], cancellationToken);

    public static async Task<string> ReadFile(string service, string path, CancellationToken cancellationToken)
    {
        var file = Path.GetTempFileName();
        try
        {
            await Compose(["cp", $"{service}:{path}", file], cancellationToken);
            return await File.ReadAllTextAsync(file, cancellationToken);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static Task<string> Compose(string[] command, CancellationToken cancellationToken) =>
        ProcessRunner.Run("docker", ["compose", .. _files, .. command], RepositoryPaths.Root, cancellationToken);
}
