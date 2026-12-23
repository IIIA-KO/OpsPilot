using System;
using System.Net;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222210440_AuthenticationPersistence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_users_email",
            table: "users");

        migrationBuilder.AddColumn<int>(
            name: "access_failed_count",
            table: "users",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "concurrency_stamp",
            table: "users",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "email_confirmed",
            table: "users",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "lockout_enabled",
            table: "users",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "lockout_end",
            table: "users",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "normalized_email",
            table: "users",
            type: "character varying(320)",
            maxLength: 320,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "normalized_user_name",
            table: "users",
            type: "character varying(320)",
            maxLength: 320,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "password_hash",
            table: "users",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "phone_number",
            table: "users",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "phone_number_confirmed",
            table: "users",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "security_stamp",
            table: "users",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "two_factor_enabled",
            table: "users",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "user_name",
            table: "users",
            type: "character varying(320)",
            maxLength: 320,
            nullable: true);

        migrationBuilder.Sql(
            $$$"""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM users WHERE email !~ '^[[:ascii:]]*$') THEN
                    RAISE EXCEPTION '{{{DatabaseMigrator.NonAsciiEmailMessage}}}'
                        USING ERRCODE = 'check_violation';
                END IF;
                IF EXISTS (
                    SELECT 1 FROM users
                    GROUP BY upper(normalize(btrim(email, E' \t\r\n'), NFC))
                    HAVING count(*) > 1
                ) THEN
                    RAISE EXCEPTION '{{{DatabaseMigrator.DuplicateEmailMessage}}}'
                        USING ERRCODE = 'unique_violation';
                END IF;
            END $$;
            """);

        migrationBuilder.Sql(
            """
            UPDATE users SET
                email = btrim(email, E' \t\r\n'),
                user_name = btrim(email, E' \t\r\n'),
                normalized_email = upper(normalize(btrim(email, E' \t\r\n'), NFC)),
                normalized_user_name = upper(normalize(btrim(email, E' \t\r\n'), NFC)),
                security_stamp = gen_random_uuid()::text,
                concurrency_stamp = gen_random_uuid()::text,
                lockout_enabled = TRUE;
            """);

        migrationBuilder.AlterColumn<string>(
            name: "user_name",
            table: "users",
            type: "character varying(320)",
            maxLength: 320,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(320)",
            oldMaxLength: 320,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "normalized_user_name",
            table: "users",
            type: "character varying(320)",
            maxLength: 320,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(320)",
            oldMaxLength: 320,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "normalized_email",
            table: "users",
            type: "character varying(320)",
            maxLength: 320,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(320)",
            oldMaxLength: 320,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "security_stamp",
            table: "users",
            type: "text",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "concurrency_stamp",
            table: "users",
            type: "text",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.CreateTable(
            name: "audit_events",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: true),
                actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                actor_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                resource_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                resource_id = table.Column<Guid>(type: "uuid", nullable: true),
                outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                metadata = table.Column<string>(type: "jsonb", nullable: true),
                ip_address = table.Column<IPAddress>(type: "inet", nullable: true),
                user_agent = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_events", x => x.id);
                table.CheckConstraint("ck_audit_actor_type", "actor_type IN ('User', 'System', 'Worker')");
                table.CheckConstraint("ck_audit_outcome", "outcome IN ('Success', 'Failure', 'Denied')");
            });

        migrationBuilder.CreateTable(
            name: "user_sessions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                key_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                absolute_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                failed_password_checks = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_sessions", x => x.id);
                table.CheckConstraint("ck_user_session_expiration", "expires_at <= absolute_expires_at");
                table.ForeignKey(
                    name: "fk_user_sessions_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_users_normalized_email",
            table: "users",
            column: "normalized_email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_users_normalized_user_name",
            table: "users",
            column: "normalized_user_name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_audit_events_workspace_id_created_at",
            table: "audit_events",
            columns: new[] { "workspace_id", "created_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_user_sessions_expires_at",
            table: "user_sessions",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_user_sessions_key_hash",
            table: "user_sessions",
            column: "key_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_sessions_user_id",
            table: "user_sessions",
            column: "user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "audit_events");

        migrationBuilder.DropTable(
            name: "user_sessions");

        migrationBuilder.DropIndex(
            name: "ix_users_normalized_email",
            table: "users");

        migrationBuilder.DropIndex(
            name: "ix_users_normalized_user_name",
            table: "users");

        migrationBuilder.DropColumn(
            name: "access_failed_count",
            table: "users");

        migrationBuilder.DropColumn(
            name: "concurrency_stamp",
            table: "users");

        migrationBuilder.DropColumn(
            name: "email_confirmed",
            table: "users");

        migrationBuilder.DropColumn(
            name: "lockout_enabled",
            table: "users");

        migrationBuilder.DropColumn(
            name: "lockout_end",
            table: "users");

        migrationBuilder.DropColumn(
            name: "normalized_email",
            table: "users");

        migrationBuilder.DropColumn(
            name: "normalized_user_name",
            table: "users");

        migrationBuilder.DropColumn(
            name: "password_hash",
            table: "users");

        migrationBuilder.DropColumn(
            name: "phone_number",
            table: "users");

        migrationBuilder.DropColumn(
            name: "phone_number_confirmed",
            table: "users");

        migrationBuilder.DropColumn(
            name: "security_stamp",
            table: "users");

        migrationBuilder.DropColumn(
            name: "two_factor_enabled",
            table: "users");

        migrationBuilder.DropColumn(
            name: "user_name",
            table: "users");

        migrationBuilder.CreateIndex(
            name: "ix_users_email",
            table: "users",
            column: "email",
            unique: true);
    }
}
