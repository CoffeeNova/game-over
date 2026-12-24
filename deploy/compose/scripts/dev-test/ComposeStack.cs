using System.Diagnostics;

internal sealed class ComposeStack
{
    private const string Proxy = "identity-proxy";
    private const string Mailpit = "mailpit";

    // Zitadel keeps its data in PostgreSQL and is reached through the proxy, which waits for the login.
    private static readonly string[] ProviderServices = ["postgres", "zitadel", "zitadel-login", Proxy];
    private readonly Checkout _checkout;

    public ComposeStack(Checkout checkout) => _checkout = checkout;

    public async Task<List<string>> RunningServices(CancellationToken cancellationToken)
    {
        var output = await Run(["ps", "--services", "--status", "running"], cancellationToken);
        return [.. output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
    }

    // Naming the services keeps migrate out: it would migrate the developer's database.
    public async Task Start(CancellationToken cancellationToken)
    {
        await StartProvider(cancellationToken);
        // Mailpit depends on migrate in the compose file.
        await Run(["up", "-d", "--no-deps", "--no-recreate", Mailpit], cancellationToken);
    }

    public async Task EnsureProvider(CancellationToken cancellationToken)
    {
        var running = await RunningServices(cancellationToken);
        if (ProviderServices.Except(running).Any())
            await StartProvider(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> StopAllExcept(
        IEnumerable<string> runningBefore,
        CancellationToken cancellationToken
    )
    {
        string[] services = [.. ProviderServices.Append(Mailpit).Except(runningBefore)];
        if (services.Length > 0)
            await Run(["stop", .. services], cancellationToken);
        return services;
    }

    // --no-recreate keeps running containers when the compose file of this checkout differs.
    private Task<string> StartProvider(CancellationToken cancellationToken) =>
        Run(["up", "-d", "--wait", "--no-recreate", Proxy], cancellationToken);

    private async Task<string> Run(string[] arguments, CancellationToken cancellationToken)
    {
        string[] all = ["compose", "--env-file", _checkout.EnvFile, "-f", _checkout.ComposeFile, .. arguments];
        var result = await Command.Capture(new ProcessStartInfo("docker", all), cancellationToken);
        return result.ExitCode == 0
            ? result.Output
            : throw new ScriptFailure($"docker compose {arguments[0]} failed: {result.Error.Trim()}");
    }
}
