namespace GameOver.Host.IntegrationTests.Migrations;

public sealed class MigrateCommandTests
{
    private const string Migrate = "migrate";

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Migrate_CreatesEveryModuleHistory_WhenDatabaseIsEmpty()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);

        // Act
        var result = await HostProcess.Run([Migrate], connectionString, CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        foreach (var schema in DatabaseInspector.ModuleSchemas)
        {
            var ids = await DatabaseInspector.MigrationIds(connectionString, schema, CancellationToken);
            ids.ShouldNotBeEmpty(schema);
            ids[0].ShouldEndWith("_Initial", Case.Sensitive, schema);
        }
    }

    [Test]
    public async Task Migrate_AppliesNothing_WhenRunTwice()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        var first = await HostProcess.Run([Migrate], connectionString, CancellationToken);
        first.ExitCode.ShouldBe(0, first.Output);
        var before = await AllMigrationIds(connectionString);

        // Act
        var second = await HostProcess.Run([Migrate], connectionString, CancellationToken);

        // Assert
        second.ExitCode.ShouldBe(0, second.Output);
        var after = await AllMigrationIds(connectionString);
        after.ShouldBe(before);
    }

    [Test]
    public async Task Migrate_ExitsWithNonZero_WhenDatabaseIsUnreachable()
    {
        // Act
        var result = await HostProcess.Run(
            [Migrate],
            "Host=127.0.0.1;Port=1;Timeout=2;Username=x;Password=x;Database=x",
            CancellationToken
        );

        // Assert
        result.ExitCode.ShouldNotBe(0, result.Output);
    }

    [Test]
    public async Task Migrate_ExitsWithNonZero_WhenConnectionStringIsMissing()
    {
        // Act
        var result = await HostProcess.Run([Migrate], connectionString: null, CancellationToken);

        // Assert
        result.ExitCode.ShouldNotBe(0, result.Output);
        result.Output.ShouldContain("Database__ConnectionString");
    }

    [Test]
    public async Task Run_ExitsWithCode2_WhenCommandIsUnknown()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);

        // Act
        var result = await HostProcess.Run(["migrat"], connectionString, CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2, result.Output);
        result.Output.ShouldContain("migrat");
        foreach (var schema in DatabaseInspector.ModuleSchemas)
        {
            var exists = await DatabaseInspector.SchemaExists(connectionString, schema, CancellationToken);
            exists.ShouldBeFalse(schema);
        }
    }

    private static async Task<List<string>> AllMigrationIds(string connectionString)
    {
        List<string> ids = [];
        foreach (var schema in DatabaseInspector.ModuleSchemas)
            ids.AddRange(await DatabaseInspector.MigrationIds(connectionString, schema, CancellationToken));
        return ids;
    }
}
