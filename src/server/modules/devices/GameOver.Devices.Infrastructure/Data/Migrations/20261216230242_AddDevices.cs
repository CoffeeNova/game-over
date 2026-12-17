using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Devices.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261216230242_AddDevices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(name: "devices");

        migrationBuilder.CreateTable(
            name: "devices",
            schema: "devices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                platform = table.Column<string>(type: "text", nullable: false),
                os_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                client_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_devices", x => x.id);
            }
        );

        migrationBuilder.CreateIndex(
            name: "ix_devices_family_id",
            schema: "devices",
            table: "devices",
            column: "family_id"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "devices", schema: "devices");
    }
}
