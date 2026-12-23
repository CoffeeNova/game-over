internal static class ZitadelTokens
{
    private const string Container = "gameover-dev-zitadel-1";

    // Creates users and signs in as any user of the instance; it cannot delete users.
    public static Task<string> LoginClient(CancellationToken cancellationToken) =>
        Read("/zitadel/bootstrap/login-client.pat", cancellationToken);

    // The instance owner. Only for deleting users.
    public static Task<string> Bootstrap(CancellationToken cancellationToken) =>
        Read("/zitadel/admin/admin.pat", cancellationToken);

    private static async Task<string> Read(string path, CancellationToken cancellationToken)
    {
        var file = Path.GetTempFileName();
        try
        {
            await Command.Run("docker", ["cp", $"{Container}:{path}", file], cancellationToken);
            var token = await File.ReadAllTextAsync(file, cancellationToken);
            return token.Trim();
        }
        finally
        {
            File.Delete(file);
        }
    }
}
