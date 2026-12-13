using Npgsql;

namespace GameOver.Host.IntegrationTests.Families;

internal static class FamilyMemberDatabase
{
    private const string InsertMember = """
        INSERT INTO families.family_members (id, family_id, parent_id, created_at, updated_at)
        VALUES (@id, @family_id, @parent_id, now(), now())
        """;

    private const string DeleteMember = """
        DELETE FROM families.family_members WHERE family_id = @family_id AND parent_id = @parent_id
        """;

    public static async Task Add(
        string connectionString,
        Guid familyId,
        Guid parentId,
        CancellationToken cancellationToken
    )
    {
        await using var connection = await Open(connectionString, cancellationToken);
        await using var command = Command(InsertMember, connection, familyId, parentId);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task Remove(
        string connectionString,
        Guid familyId,
        Guid parentId,
        CancellationToken cancellationToken
    )
    {
        await using var connection = await Open(connectionString, cancellationToken);
        await using var command = Command(DeleteMember, connection, familyId, parentId);
        var deleted = await command.ExecuteNonQueryAsync(cancellationToken);
        deleted.ShouldBe(1);
    }

    private static async Task<NpgsqlConnection> Open(string connectionString, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static NpgsqlCommand Command(string sql, NpgsqlConnection connection, Guid familyId, Guid parentId)
    {
        var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("family_id", familyId);
        command.Parameters.AddWithValue("parent_id", parentId);
        return command;
    }
}
