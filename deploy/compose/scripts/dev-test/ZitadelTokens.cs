internal static class ZitadelTokens
{
    // Creates users and signs in as any user of the instance; it cannot delete users.
    public static Task<string> LoginClient(CancellationToken cancellationToken) =>
        Read("/zitadel/bootstrap/login-client.pat", cancellationToken);

    // The instance owner. Only for deleting users.
    public static Task<string> Bootstrap(CancellationToken cancellationToken) =>
        Read(DevEnvironment.AdminTokenPath, cancellationToken);

    private static Task<string> Read(string path, CancellationToken cancellationToken) =>
        ContainerFile.Read(DevEnvironment.ZitadelContainer, path, cancellationToken);
}
