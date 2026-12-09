using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Identity.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261208095315_AddEmailVerification : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "created_at",
            schema: "identity",
            table: "users",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(
                new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Unspecified),
                new TimeSpan(0, 0, 0, 0, 0)
            )
        );

        migrationBuilder.AddColumn<string>(
            name: "locale",
            schema: "identity",
            table: "users",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true
        );

        migrationBuilder.CreateTable(
            name: "pending_registrations",
            schema: "identity",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                password_hash = table.Column<string>(type: "text", nullable: false),
                locale = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_pending_registrations", x => x.id);
                table.ForeignKey(
                    name: "fk_pending_registrations_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "identity",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade
                );
            }
        );

        migrationBuilder.CreateTable(
            name: "sent_emails",
            schema: "identity",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sent_emails", x => x.id);
            }
        );

        migrationBuilder.CreateIndex(
            name: "ix_pending_registrations_token_hash",
            schema: "identity",
            table: "pending_registrations",
            column: "token_hash",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "ix_pending_registrations_user_id",
            schema: "identity",
            table: "pending_registrations",
            column: "user_id"
        );

        migrationBuilder.CreateIndex(
            name: "ix_sent_emails_sent_at",
            schema: "identity",
            table: "sent_emails",
            column: "sent_at"
        );

        migrationBuilder.CreateIndex(
            name: "ix_sent_emails_user_id_sent_at",
            schema: "identity",
            table: "sent_emails",
            columns: new[] { "user_id", "sent_at" }
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "pending_registrations", schema: "identity");

        migrationBuilder.DropTable(name: "sent_emails", schema: "identity");

        migrationBuilder.DropColumn(name: "created_at", schema: "identity", table: "users");

        migrationBuilder.DropColumn(name: "locale", schema: "identity", table: "users");
    }
}
