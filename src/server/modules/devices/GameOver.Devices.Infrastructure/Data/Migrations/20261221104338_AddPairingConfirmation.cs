using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameOver.Devices.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261221104338_AddPairingConfirmation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "abandoned_at",
            schema: "devices",
            table: "pairings",
            type: "timestamp with time zone",
            nullable: true
        );

        migrationBuilder.AddColumn<Guid>(
            name: "claimed_by",
            schema: "devices",
            table: "pairings",
            type: "uuid",
            nullable: true
        );

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "completed_at",
            schema: "devices",
            table: "pairings",
            type: "timestamp with time zone",
            nullable: true
        );

        migrationBuilder.AddColumn<int>(
            name: "completion_attempts",
            schema: "devices",
            table: "pairings",
            type: "integer",
            nullable: false,
            defaultValue: 0
        );

        migrationBuilder.AddColumn<string>(
            name: "device_name",
            schema: "devices",
            table: "pairings",
            type: "character varying(60)",
            maxLength: 60,
            nullable: true
        );

        migrationBuilder.AddColumn<Guid>(
            name: "family_id",
            schema: "devices",
            table: "pairings",
            type: "uuid",
            nullable: true
        );

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "identity_released_at",
            schema: "devices",
            table: "pairings",
            type: "timestamp with time zone",
            nullable: true
        );

        migrationBuilder.CreateIndex(
            name: "ix_pairings_abandoned_at",
            schema: "devices",
            table: "pairings",
            column: "abandoned_at",
            filter: "identity_released_at IS NULL"
        );

        migrationBuilder.CreateIndex(
            name: "ix_pairings_confirmed_at",
            schema: "devices",
            table: "pairings",
            column: "confirmed_at",
            filter: "completed_at IS NULL AND abandoned_at IS NULL"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "ix_pairings_abandoned_at", schema: "devices", table: "pairings");

        migrationBuilder.DropIndex(name: "ix_pairings_confirmed_at", schema: "devices", table: "pairings");

        migrationBuilder.DropColumn(name: "abandoned_at", schema: "devices", table: "pairings");

        migrationBuilder.DropColumn(name: "claimed_by", schema: "devices", table: "pairings");

        migrationBuilder.DropColumn(name: "completed_at", schema: "devices", table: "pairings");

        migrationBuilder.DropColumn(name: "completion_attempts", schema: "devices", table: "pairings");

        migrationBuilder.DropColumn(name: "device_name", schema: "devices", table: "pairings");

        migrationBuilder.DropColumn(name: "family_id", schema: "devices", table: "pairings");

        migrationBuilder.DropColumn(name: "identity_released_at", schema: "devices", table: "pairings");
    }
}
