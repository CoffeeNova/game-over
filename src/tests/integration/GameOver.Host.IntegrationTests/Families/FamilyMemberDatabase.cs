using Npgsql;

namespace GameOver.Host.IntegrationTests.Families;

internal static class FamilyMemberDatabase
{
    private const string InsertFamily = """
        INSERT INTO families.families (id, family_id, name, time_zone, created_at, updated_at)
        VALUES (@family_id, @family_id, 'Test family', 'Etc/UTC', now(), now())
        ON CONFLICT (id) DO NOTHING
        """;

    private const string InsertMember = """
        INSERT INTO families.family_members (id, family_id, parent_id, role, created_at, updated_at)
        VALUES (@id, @family_id, @parent_id, 'Admin', now(), now())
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
        await using var family = Command(InsertFamily, connection, familyId);
        await family.ExecuteNonQueryAsync(cancellationToken);
        await using var member = Command(InsertMember, connection, familyId, parentId);
        member.Parameters.AddWithValue("id", Guid.CreateVersion7());
        await member.ExecuteNonQueryAsync(cancellationToken);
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

    private static NpgsqlCommand Command(string sql, NpgsqlConnection connection, Guid familyId)
    {
        var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("family_id", familyId);
        return command;
    }

    private static NpgsqlCommand Command(string sql, NpgsqlConnection connection, Guid familyId, Guid parentId)
    {
        var command = Command(sql, connection, familyId);
        command.Parameters.AddWithValue("parent_id", parentId);
        return command;
    }
}
