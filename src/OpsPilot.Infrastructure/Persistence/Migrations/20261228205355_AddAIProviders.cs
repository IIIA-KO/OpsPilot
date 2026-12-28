using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228205355_AddAIProviders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "default_ai_provider_id",
            table: "workspaces",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "main_result_version",
            table: "investigations",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ai_provider_id",
            table: "investigation_results",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ai_provider_name",
            table: "investigation_results",
            type: "character varying(150)",
            maxLength: 150,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "included_evidence_count",
            table: "investigation_results",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "total_evidence_count",
            table: "investigation_results",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ai_provider_id",
            table: "background_jobs",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ai_provider_id",
            table: "analysis_requests",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ai_provider_name",
            table: "analysis_requests",
            type: "character varying(150)",
            maxLength: 150,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ai_providers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                kind = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                base_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                consented_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                consented_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                last_validated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                encrypted_api_key = table.Column<byte[]>(type: "bytea", nullable: true),
                encryption_key_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                maximum_input_tokens = table.Column<int>(type: "integer", nullable: false),
                maximum_output_tokens = table.Column<int>(type: "integer", nullable: false),
                timeout_seconds = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ai_providers", x => x.id);
                table.UniqueConstraint("ak_ai_providers_workspace_id_id", x => new { x.workspace_id, x.id });
                table.CheckConstraint("ck_ai_provider_api_key", "(encrypted_api_key IS NULL) = (encryption_key_version IS NULL)");
                table.CheckConstraint("ck_ai_provider_consent", "(consented_at IS NULL) = (consented_by_user_id IS NULL)");
                table.CheckConstraint("ck_ai_provider_deleted", "deleted_at IS NULL OR (encrypted_api_key IS NULL AND consented_at IS NULL)");
                table.CheckConstraint("ck_ai_provider_kind", "kind IN ('OpenAICompatible', 'Anthropic')");
                table.ForeignKey(
                    name: "fk_ai_providers_users_consented_by_user_id",
                    column: x => x.consented_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_ai_providers_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "analysis_runs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                investigation_id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                ai_provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                ai_provider_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                result_version = table.Column<int>(type: "integer", nullable: true),
                failure_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                failure_message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_analysis_runs", x => x.id);
                table.CheckConstraint("ck_analysis_run_failure", "(status = 'Failed') = (failure_code IS NOT NULL)");
                table.CheckConstraint("ck_analysis_run_result", "(status = 'Completed') = (result_version IS NOT NULL)");
                table.CheckConstraint("ck_analysis_run_status", "status IN ('Pending', 'Completed', 'Failed')");
                table.ForeignKey(
                    name: "fk_analysis_runs_ai_providers_workspace_id_ai_provider_id",
                    columns: x => new { x.workspace_id, x.ai_provider_id },
                    principalTable: "ai_providers",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_analysis_runs_investigations_workspace_id_investigation_id",
                    columns: x => new { x.workspace_id, x.investigation_id },
                    principalTable: "investigations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_analysis_runs_users_requested_by_user_id",
                    column: x => x.requested_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_workspaces_id_default_ai_provider_id",
            table: "workspaces",
            columns: new[] { "id", "default_ai_provider_id" });

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_workspace_id_ai_provider_id",
            table: "background_jobs",
            columns: new[] { "workspace_id", "ai_provider_id" });

        migrationBuilder.CreateIndex(
            name: "ix_ai_providers_consented_by_user_id",
            table: "ai_providers",
            column: "consented_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_ai_providers_workspace_id_name",
            table: "ai_providers",
            columns: new[] { "workspace_id", "name" },
            unique: true,
            filter: "deleted_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_analysis_runs_job_id",
            table: "analysis_runs",
            column: "job_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_analysis_runs_requested_by_user_id",
            table: "analysis_runs",
            column: "requested_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_analysis_runs_workspace_id_ai_provider_id",
            table: "analysis_runs",
            columns: new[] { "workspace_id", "ai_provider_id" });

        migrationBuilder.CreateIndex(
            name: "ix_analysis_runs_workspace_id_investigation_id_created_at",
            table: "analysis_runs",
            columns: new[] { "workspace_id", "investigation_id", "created_at" });

        migrationBuilder.AddForeignKey(
            name: "fk_background_jobs_ai_providers_workspace_id_ai_provider_id",
            table: "background_jobs",
            columns: new[] { "workspace_id", "ai_provider_id" },
            principalTable: "ai_providers",
            principalColumns: new[] { "workspace_id", "id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_workspaces_ai_providers_id_default_ai_provider_id",
            table: "workspaces",
            columns: new[] { "id", "default_ai_provider_id" },
            principalTable: "ai_providers",
            principalColumns: new[] { "workspace_id", "id" },
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_background_jobs_ai_providers_workspace_id_ai_provider_id",
            table: "background_jobs");

        migrationBuilder.DropForeignKey(
            name: "fk_workspaces_ai_providers_id_default_ai_provider_id",
            table: "workspaces");

        migrationBuilder.DropTable(
            name: "analysis_runs");

        migrationBuilder.DropTable(
            name: "ai_providers");

        migrationBuilder.DropIndex(
            name: "ix_workspaces_id_default_ai_provider_id",
            table: "workspaces");

        migrationBuilder.DropIndex(
            name: "ix_background_jobs_workspace_id_ai_provider_id",
            table: "background_jobs");

        migrationBuilder.DropColumn(
            name: "default_ai_provider_id",
            table: "workspaces");

        migrationBuilder.DropColumn(
            name: "main_result_version",
            table: "investigations");

        migrationBuilder.DropColumn(
            name: "ai_provider_id",
            table: "investigation_results");

        migrationBuilder.DropColumn(
            name: "ai_provider_name",
            table: "investigation_results");

        migrationBuilder.DropColumn(
            name: "included_evidence_count",
            table: "investigation_results");

        migrationBuilder.DropColumn(
            name: "total_evidence_count",
            table: "investigation_results");

        migrationBuilder.DropColumn(
            name: "ai_provider_id",
            table: "background_jobs");

        migrationBuilder.DropColumn(
            name: "ai_provider_id",
            table: "analysis_requests");

        migrationBuilder.DropColumn(
            name: "ai_provider_name",
            table: "analysis_requests");
    }
}
