using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Families.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261214192041_AddFamilies : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "role",
            schema: "families",
            table: "family_members",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Admin"
        );

        migrationBuilder.CreateTable(
            name: "families",
            schema: "families",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_families", x => x.id);
            }
        );

        migrationBuilder.AddForeignKey(
            name: "fk_family_members_families_family_id",
            schema: "families",
            table: "family_members",
            column: "family_id",
            principalSchema: "families",
            principalTable: "families",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_family_members_families_family_id",
            schema: "families",
            table: "family_members"
        );

        migrationBuilder.DropTable(name: "families", schema: "families");

        migrationBuilder.DropColumn(name: "role", schema: "families", table: "family_members");
    }
}
