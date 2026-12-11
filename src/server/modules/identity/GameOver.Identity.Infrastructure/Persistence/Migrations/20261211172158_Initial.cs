using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Identity.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261211172158_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(name: "identity");

        migrationBuilder.CreateTable(
            name: "parents",
            schema: "identity",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                issuer = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_parents", x => x.id);
            }
        );

        migrationBuilder.CreateIndex(name: "ix_parents_email", schema: "identity", table: "parents", column: "email");

        migrationBuilder.CreateIndex(
            name: "ix_parents_issuer_subject",
            schema: "identity",
            table: "parents",
            columns: new[] { "issuer", "subject" },
            unique: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "parents", schema: "identity");
    }
}
