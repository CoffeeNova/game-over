using Npgsql;

namespace GameOver.Host.IntegrationTests.Families;

// The rows of families.outbox_messages, read and written with direct SQL.
internal static class StoredOutbox
{
    private const string Insert = """
        INSERT INTO families.outbox_messages (id, type, family_id, payload, occurred_at, failed_attempts)
        VALUES (@id, 'families.child-profile-removed', @family_id,
            jsonb_build_object('FamilyId', @family_id, 'ChildId', @child_id), @occurred_at, 0)
        """;

    private const string CountOfFamily = """
        SELECT count(*)::integer FROM families.outbox_messages WHERE family_id = @family_id
        """;

    private const string AttemptsOfFamily = """
        SELECT failed_attempts FROM families.outbox_messages WHERE family_id = @family_id
        """;

    private const string Age = """
        UPDATE families.outbox_messages SET occurred_at = occurred_at - @age WHERE family_id = @family_id
        """;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    public static async Task Add(string connectionString, Guid familyId, Guid childId, DateTimeOffset occurredAt)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var command = Command(dataSource, Insert, familyId);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("child_id", childId);
        command.Parameters.AddWithValue("occurred_at", occurredAt);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    public static Task<int> Count(string connectionString, Guid familyId) =>
        Number(connectionString, CountOfFamily, familyId);

    public static Task<int> FailedAttempts(string connectionString, Guid familyId) =>
        Number(connectionString, AttemptsOfFamily, familyId);

    public static async Task MakeOlder(string connectionString, Guid familyId, TimeSpan age)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var command = Command(dataSource, Age, familyId);
        command.Parameters.AddWithValue("age", age);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    private static async Task<int> Number(string connectionString, string sql, Guid familyId)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var command = Command(dataSource, sql, familyId);
        var value = await command.ExecuteScalarAsync(Cancellation);
        return value.ShouldBeOfType<int>();
    }

    private static NpgsqlCommand Command(NpgsqlDataSource dataSource, string sql, Guid familyId)
    {
        var command = dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("family_id", familyId);
        return command;
    }
}
