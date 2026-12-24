using System.Diagnostics;

internal static class TestDatabase
{
    public const string Name = "gameover_test";
    public const string ConnectionString = $"Host=localhost;Port=5432;Username=postgres;Database={Name}";
    private const string Container = "gameover-dev-postgres-1";
    private const string MaintenanceDatabase = "postgres";
    private const string DevelopmentDatabase = "gameover";

    public static async Task<bool> IsServerRunning(CancellationToken cancellationToken)
    {
        var names = await Command.Run(
            "docker",
            ["ps", "--filter", $"name=^{Container}$", "--format", "{{.Names}}"],
            cancellationToken
        );
        return names.Trim() == Container;
    }

    public static Task<bool> Exists(CancellationToken cancellationToken) => Exists(Name, cancellationToken);

    public static Task Create(CancellationToken cancellationToken) =>
        Psql(MaintenanceDatabase, $"CREATE DATABASE {Name}", cancellationToken);

    public static Task Drop(CancellationToken cancellationToken) =>
        Psql(MaintenanceDatabase, $"DROP DATABASE IF EXISTS {Name} WITH (FORCE)", cancellationToken);

    public static Task<IReadOnlyList<string>> Query(string sql, CancellationToken cancellationToken) =>
        Psql(Name, sql, cancellationToken);

    // Leaves out the PCs that the development database knows too: after a copy of it into the test database, their
    // users are the developer's own.
    public static async Task<IReadOnlyList<string>> DeviceUserIds(CancellationToken cancellationToken)
    {
        if (!await Exists(cancellationToken))
            return [];

        var tested = await DeviceUserIds(Name, cancellationToken);
        if (!await Exists(DevelopmentDatabase, cancellationToken))
            return tested;

        return [.. tested.Except(await DeviceUserIds(DevelopmentDatabase, cancellationToken))];
    }

    private static async Task<bool> Exists(string database, CancellationToken cancellationToken)
    {
        var rows = await Psql(
            MaintenanceDatabase,
            $"select 1 from pg_database where datname = '{database}'",
            cancellationToken
        );
        return rows.Count > 0;
    }

    // The API stores the claim of a pairing, creates the user under the device ID, and stores the identity last,
    // so after a failure or a killed API only the pairing knows the user.
    private static async Task<IReadOnlyList<string>> DeviceUserIds(string database, CancellationToken cancellationToken)
    {
        var identities = await Column(database, "identity.device_identities", "subject", cancellationToken);
        var pairings = await Column(database, "devices.pairings", "device_id", cancellationToken);
        return [.. identities.Union(pairings)];
    }

    // An interrupted up leaves a database without tables.
    private static async Task<IReadOnlyList<string>> Column(
        string database,
        string table,
        string column,
        CancellationToken cancellationToken
    )
    {
        var exists = await Psql(database, $"select to_regclass('{table}') is not null", cancellationToken);
        return exists is ["t"]
            ? await Psql(database, $"select {column} from {table} where {column} is not null", cancellationToken)
            : [];
    }

    private static async Task<IReadOnlyList<string>> Psql(
        string database,
        string sql,
        CancellationToken cancellationToken
    )
    {
        string[] arguments = ["exec", Container, "psql", "-U", "postgres", "-d", database];
        string[] options = ["-v", "ON_ERROR_STOP=1", "-At", "-c", sql];
        var startInfo = new ProcessStartInfo("docker", [.. arguments, .. options]);
        var result = await Command.Capture(startInfo, cancellationToken);
        return result.ExitCode == 0
            ? result.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : throw new ScriptFailure($"PostgreSQL refused a statement: {result.Error.Trim()}");
    }
}
