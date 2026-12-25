using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Windows.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261225192607_AddFamilyTime : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "provisional_run",
            table: "usage_intervals",
            type: "TEXT",
            nullable: true
        );

        migrationBuilder.CreateTable(
            name: "clock_state",
            columns: table => new
            {
                id = table.Column<Guid>(type: "TEXT", nullable: false),
                last_known_at = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                time_zone_id = table.Column<string>(type: "TEXT", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_clock_state", x => x.id);
            }
        );

        migrationBuilder.InsertData(
            table: "clock_state",
            columns: new[] { "id", "last_known_at", "time_zone_id" },
            values: new object[] { new Guid("00000000-0000-0000-0000-000000000001"), null, null }
        );

        migrationBuilder.CreateIndex(
            name: "ix_usage_intervals_provisional_run",
            table: "usage_intervals",
            column: "provisional_run"
        );

        migrationBuilder.CreateIndex(name: "ix_usage_intervals_sid", table: "usage_intervals", column: "sid");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "clock_state");

        migrationBuilder.DropIndex(name: "ix_usage_intervals_provisional_run", table: "usage_intervals");

        migrationBuilder.DropIndex(name: "ix_usage_intervals_sid", table: "usage_intervals");

        migrationBuilder.DropColumn(name: "provisional_run", table: "usage_intervals");
    }
}
