using System.Diagnostics;

internal static class TestDatabase
{
    public const string Name = "gameover_test";
    public const string ConnectionString = $"Host=localhost;Port=5432;Username=postgres;Database={Name}";
    private const string Container = "gameover-dev-postgres-1";
    private const string MaintenanceDatabase = "postgres";
    private const string IdentitiesTable = "identity.device_identities";

    public static async Task<bool> IsServerRunning(CancellationToken cancellationToken)
    {
        var names = await Command.Run(
            "docker",
            ["ps", "--filter", $"name=^{Container}$", "--format", "{{.Names}}"],
            cancellationToken
        );
        return names.Trim() == Container;
    }

    public static async Task<bool> Exists(CancellationToken cancellationToken)
    {
        var rows = await Psql(
            MaintenanceDatabase,
            $"select 1 from pg_database where datname = '{Name}'",
            cancellationToken
        );
        return rows.Count > 0;
    }

    public static Task Create(CancellationToken cancellationToken) =>
        Psql(MaintenanceDatabase, $"CREATE DATABASE {Name}", cancellationToken);

    public static Task Drop(CancellationToken cancellationToken) =>
        Psql(MaintenanceDatabase, $"DROP DATABASE IF EXISTS {Name} WITH (FORCE)", cancellationToken);

    public static Task<IReadOnlyList<string>> Query(string sql, CancellationToken cancellationToken) =>
        Psql(Name, sql, cancellationToken);

    // An interrupted up leaves no database or no tables.
    public static async Task<IReadOnlyList<string>> DeviceSubjects(CancellationToken cancellationToken)
    {
        if (!await Exists(cancellationToken))
            return [];

        var table = await Query($"select to_regclass('{IdentitiesTable}') is not null", cancellationToken);
        return table is ["t"] ? await Query($"select subject from {IdentitiesTable}", cancellationToken) : [];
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
