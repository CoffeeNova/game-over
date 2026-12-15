using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Families.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261215113530_AddChildProfiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "child_profiles",
            schema: "families",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                display_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                avatar = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_child_profiles", x => x.id);
                table.ForeignKey(
                    name: "fk_child_profiles_families_family_id",
                    column: x => x.family_id,
                    principalSchema: "families",
                    principalTable: "families",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade
                );
            }
        );

        migrationBuilder.CreateIndex(
            name: "ix_child_profiles_family_id",
            schema: "families",
            table: "child_profiles",
            column: "family_id"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "child_profiles", schema: "families");
    }
}
