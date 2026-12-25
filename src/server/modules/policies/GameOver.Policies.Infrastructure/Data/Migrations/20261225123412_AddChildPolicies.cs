using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Policies.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261225123412_AddChildPolicies : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "policies");

        migrationBuilder.CreateTable(
            name: "child_policies",
            schema: "policies",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                child_id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                shared_limits = table.Column<string>(type: "jsonb", nullable: false),
                device_limits = table.Column<string>(type: "jsonb", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_child_policies", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "child_policy_versions",
            schema: "policies",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                child_id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                shared_limits = table.Column<string>(type: "jsonb", nullable: false),
                device_limits = table.Column<string>(type: "jsonb", nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                changed_by = table.Column<Guid>(type: "uuid", nullable: true),
                reason = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_child_policy_versions", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_child_policies_child_id",
            schema: "policies",
            table: "child_policies",
            column: "child_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_child_policy_versions_child_id_version",
            schema: "policies",
            table: "child_policy_versions",
            columns: new[] { "child_id", "version" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "child_policies",
            schema: "policies");

        migrationBuilder.DropTable(
            name: "child_policy_versions",
            schema: "policies");
    }
}
