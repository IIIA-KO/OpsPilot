using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222140402_InitialSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "users",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                display_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                external_subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "workspaces",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_workspaces", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "idempotency_records",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                operation_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                idempotency_key = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                request_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_idempotency_records", x => x.id);
                table.CheckConstraint("ck_idempotency_expiration", "expires_at > created_at");
                table.ForeignKey(
                    name: "fk_idempotency_records_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_idempotency_records_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "investigations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cancellation_requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                failure_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                failure_message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                incident_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                incident_ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_investigations", x => x.id);
                table.UniqueConstraint("ak_investigations_workspace_id_id", x => new { x.workspace_id, x.id });
                table.CheckConstraint("ck_investigation_status", "status IN ('Draft', 'Queued', 'CollectingEvidence', 'Analyzing', 'Completed', 'Failed', 'Cancelled')");
                table.CheckConstraint("ck_investigation_time_range", "incident_ended_at > incident_started_at");
                table.ForeignKey(
                    name: "fk_investigations_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_investigations_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "workspace_memberships",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                role = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_workspace_memberships", x => x.id);
                table.CheckConstraint("ck_workspace_membership_role", "role IN ('Owner', 'Admin', 'Member', 'Viewer')");
                table.ForeignKey(
                    name: "fk_workspace_memberships_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_workspace_memberships_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "background_jobs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                investigation_id = table.Column<Guid>(type: "uuid", nullable: false),
                initiated_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                job_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                max_attempts = table.Column<int>(type: "integer", nullable: false),
                available_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                locked_by = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                heartbeat_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                last_error_message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_background_jobs", x => x.id);
                table.CheckConstraint("ck_background_job_attempts", "attempts >= 0 AND max_attempts > 0 AND attempts <= max_attempts");
                table.CheckConstraint("ck_background_job_lease", "status <> 'Processing' OR (locked_by IS NOT NULL AND locked_until IS NOT NULL)");
                table.CheckConstraint("ck_background_job_status", "status IN ('Pending', 'Processing', 'Completed', 'Failed', 'Cancelled')");
                table.ForeignKey(
                    name: "fk_background_jobs_investigations_workspace_id_investigation_id",
                    columns: x => new { x.workspace_id, x.investigation_id },
                    principalTable: "investigations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_background_jobs_users_initiated_by_user_id",
                    column: x => x.initiated_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_expired_leases",
            table: "background_jobs",
            column: "locked_until",
            filter: "status = 'Processing'");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_initiated_by_user_id",
            table: "background_jobs",
            column: "initiated_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_pending",
            table: "background_jobs",
            columns: new[] { "available_at", "created_at" },
            filter: "status = 'Pending'");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_workspace_id_investigation_id",
            table: "background_jobs",
            columns: new[] { "workspace_id", "investigation_id" });

        migrationBuilder.CreateIndex(
            name: "ux_background_jobs_active_investigation",
            table: "background_jobs",
            column: "investigation_id",
            unique: true,
            filter: "status IN ('Pending', 'Processing')");

        migrationBuilder.CreateIndex(
            name: "ix_idempotency_records_expires_at",
            table: "idempotency_records",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_idempotency_records_user_id",
            table: "idempotency_records",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ux_idempotency_records_scope",
            table: "idempotency_records",
            columns: new[] { "workspace_id", "user_id", "operation_name", "idempotency_key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_investigations_created_by_user_id",
            table: "investigations",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_investigations_workspace_id_created_at",
            table: "investigations",
            columns: new[] { "workspace_id", "created_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_investigations_workspace_id_status",
            table: "investigations",
            columns: new[] { "workspace_id", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_users_email",
            table: "users",
            column: "email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_users_external_subject",
            table: "users",
            column: "external_subject",
            unique: true,
            filter: "external_subject IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_workspace_memberships_user_id",
            table: "workspace_memberships",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_workspace_memberships_workspace_id_user_id",
            table: "workspace_memberships",
            columns: new[] { "workspace_id", "user_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_workspaces_slug",
            table: "workspaces",
            column: "slug",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "background_jobs");

        migrationBuilder.DropTable(
            name: "idempotency_records");

        migrationBuilder.DropTable(
            name: "workspace_memberships");

        migrationBuilder.DropTable(
            name: "investigations");

        migrationBuilder.DropTable(
            name: "users");

        migrationBuilder.DropTable(
            name: "workspaces");
    }
}
