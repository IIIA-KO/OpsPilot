using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261224133728_KnownDevices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "known_devices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                key_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                failed_password_checks = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_known_devices", x => x.id);
                table.ForeignKey(
                    name: "fk_known_devices_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_known_devices_expires_at",
            table: "known_devices",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_known_devices_key_hash",
            table: "known_devices",
            column: "key_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_known_devices_user_id",
            table: "known_devices",
            column: "user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "known_devices");
    }
}
