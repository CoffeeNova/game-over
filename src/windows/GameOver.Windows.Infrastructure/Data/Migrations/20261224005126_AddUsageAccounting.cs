using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Windows.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261224005126_AddUsageAccounting : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "controlled_accounts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "TEXT", nullable: false),
                sid = table.Column<string>(type: "TEXT", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_controlled_accounts", x => x.id);
            }
        );

        migrationBuilder.CreateTable(
            name: "usage_intervals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "TEXT", nullable: false),
                sid = table.Column<string>(type: "TEXT", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                duration = table.Column<TimeSpan>(type: "TEXT", nullable: false),
                is_closed = table.Column<bool>(type: "INTEGER", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_usage_intervals", x => x.id);
            }
        );

        migrationBuilder.CreateIndex(
            name: "ix_controlled_accounts_sid",
            table: "controlled_accounts",
            column: "sid",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "ix_usage_intervals_is_closed",
            table: "usage_intervals",
            column: "is_closed",
            filter: "NOT is_closed"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "controlled_accounts");

        migrationBuilder.DropTable(name: "usage_intervals");
    }
}
