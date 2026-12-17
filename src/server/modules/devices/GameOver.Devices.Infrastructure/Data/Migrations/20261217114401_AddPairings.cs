using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Devices.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261217114401_AddPairings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "pairings",
            schema: "devices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_code = table.Column<string>(
                    type: "character(8)",
                    fixedLength: true,
                    maxLength: 8,
                    nullable: false
                ),
                public_key = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                os_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                client_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                device_id = table.Column<Guid>(type: "uuid", nullable: true),
                claimed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_pairings", x => x.id);
            }
        );

        migrationBuilder.CreateIndex(
            name: "ix_pairings_device_id",
            schema: "devices",
            table: "pairings",
            column: "device_id",
            unique: true,
            filter: "device_id IS NOT NULL"
        );

        migrationBuilder.CreateIndex(
            name: "ix_pairings_expires_at",
            schema: "devices",
            table: "pairings",
            column: "expires_at"
        );

        migrationBuilder.CreateIndex(
            name: "ix_pairings_user_code",
            schema: "devices",
            table: "pairings",
            column: "user_code",
            unique: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "pairings", schema: "devices");
    }
}
