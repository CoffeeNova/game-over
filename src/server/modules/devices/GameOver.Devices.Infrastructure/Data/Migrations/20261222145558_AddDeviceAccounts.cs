using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Devices.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261222145558_AddDeviceAccounts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "device_accounts",
            schema: "devices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                device_id = table.Column<Guid>(type: "uuid", nullable: false),
                sid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                display_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                is_admin = table.Column<bool>(type: "boolean", nullable: false),
                child_id = table.Column<Guid>(type: "uuid", nullable: true),
                removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_device_accounts", x => x.id);
                table.ForeignKey(
                    name: "fk_device_accounts_devices_device_id",
                    column: x => x.device_id,
                    principalSchema: "devices",
                    principalTable: "devices",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade
                );
            }
        );

        migrationBuilder.CreateIndex(
            name: "ix_device_accounts_child_id",
            schema: "devices",
            table: "device_accounts",
            column: "child_id"
        );

        migrationBuilder.CreateIndex(
            name: "ix_device_accounts_device_id_sid",
            schema: "devices",
            table: "device_accounts",
            columns: new[] { "device_id", "sid" },
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "ix_device_accounts_removed_at",
            schema: "devices",
            table: "device_accounts",
            column: "removed_at"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "device_accounts", schema: "devices");
    }
}
