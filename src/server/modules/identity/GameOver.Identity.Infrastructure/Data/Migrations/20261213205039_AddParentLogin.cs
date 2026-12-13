using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Identity.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261213205039_AddParentLogin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "login",
            schema: "identity",
            table: "parents",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "login", schema: "identity", table: "parents");
    }
}
