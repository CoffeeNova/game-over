using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Windows.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261221111842_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "device_credentials",
            columns: table => new
            {
                id = table.Column<int>(type: "INTEGER", nullable: false),
                protected_key = table.Column<byte[]>(type: "BLOB", nullable: false),
                written_at = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_device_credentials", x => x.id);
            }
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "device_credentials");
    }
}
