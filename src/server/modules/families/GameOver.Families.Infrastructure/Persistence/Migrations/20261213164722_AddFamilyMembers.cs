using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Families.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261213164722_AddFamilyMembers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(name: "families");

        migrationBuilder.CreateTable(
            name: "family_members",
            schema: "families",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                parent_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_family_members", x => x.id);
            }
        );

        migrationBuilder.CreateIndex(
            name: "ix_family_members_family_id_parent_id",
            schema: "families",
            table: "family_members",
            columns: new[] { "family_id", "parent_id" },
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "ix_family_members_parent_id",
            schema: "families",
            table: "family_members",
            column: "parent_id"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "family_members", schema: "families");
    }
}
