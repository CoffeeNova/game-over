using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Identity.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261212181957_AddDeviceIdentities : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "device_identities",
            schema: "identity",
            columns: table => new
            {
                device_id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                public_key = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                issuer = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                key_id = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deactivated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_device_identities", x => x.device_id);
            }
        );

        migrationBuilder.CreateIndex(
            name: "ix_device_identities_issuer_subject",
            schema: "identity",
            table: "device_identities",
            columns: new[] { "issuer", "subject" },
            unique: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "device_identities", schema: "identity");
    }
}
