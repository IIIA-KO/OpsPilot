using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228223315_AddEvidenceRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_evidence_collection_signal",
            table: "evidence_collections");

        migrationBuilder.DropCheckConstraint(
            name: "ck_evidence_signal",
            table: "evidence");

        migrationBuilder.AddColumn<bool>(
            name: "ai_evidence_requests_enabled",
            table: "workspaces",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "evidence_request_id",
            table: "evidence",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "purpose",
            table: "analysis_requests",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "Analysis");

        migrationBuilder.CreateTable(
            name: "evidence_requests",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                investigation_id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                round = table.Column<int>(type: "integer", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                signal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                service_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                range_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                range_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                error_message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                query = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                item_count = table.Column<int>(type: "integer", nullable: false),
                withheld_count = table.Column<int>(type: "integer", nullable: false),
                is_truncated = table.Column<bool>(type: "boolean", nullable: false),
                covered_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_evidence_requests", x => x.id);
                table.UniqueConstraint("ak_evidence_requests_workspace_id_investigation_id_id", x => new { x.workspace_id, x.investigation_id, x.id });
                table.CheckConstraint("ck_evidence_request_error", "outcome NOT IN ('Failed', 'Rejected') OR error_code IS NOT NULL");
                table.CheckConstraint("ck_evidence_request_outcome", "outcome IN ('Collected', 'NoData', 'Failed', 'Rejected')");
                table.ForeignKey(
                    name: "fk_evidence_requests_investigations_workspace_id_investigation",
                    columns: x => new { x.workspace_id, x.investigation_id },
                    principalTable: "investigations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_evidence_collection_signal",
            table: "evidence_collections",
            sql: "signal IN ('RequestRate', 'ErrorRate', 'Latency', 'ErrorLogs', 'Logs')");

        migrationBuilder.CreateIndex(
            name: "ix_evidence_workspace_id_investigation_id_evidence_request_id",
            table: "evidence",
            columns: new[] { "workspace_id", "investigation_id", "evidence_request_id" });

        migrationBuilder.AddCheckConstraint(
            name: "ck_evidence_signal",
            table: "evidence",
            sql: "signal IN ('RequestRate', 'ErrorRate', 'Latency', 'ErrorLogs', 'Logs')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_analysis_request_purpose",
            table: "analysis_requests",
            sql: "purpose IN ('Analysis', 'EvidenceRequests')");

        migrationBuilder.CreateIndex(
            name: "ix_evidence_requests_workspace_id_investigation_id_round_posit",
            table: "evidence_requests",
            columns: new[] { "workspace_id", "investigation_id", "round", "position" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_evidence_evidence_requests_workspace_id_investigation_id_ev",
            table: "evidence",
            columns: new[] { "workspace_id", "investigation_id", "evidence_request_id" },
            principalTable: "evidence_requests",
            principalColumns: new[] { "workspace_id", "investigation_id", "id" },
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The old schema cannot hold them: it knows neither the signal Logs nor calls that only ask for evidence.
        migrationBuilder.Sql(
            """
            DELETE FROM evidence WHERE evidence_request_id IS NOT NULL;
            DELETE FROM analysis_requests WHERE purpose = 'EvidenceRequests';
            """
        );

        migrationBuilder.DropForeignKey(
            name: "fk_evidence_evidence_requests_workspace_id_investigation_id_ev",
            table: "evidence");

        migrationBuilder.DropTable(
            name: "evidence_requests");

        migrationBuilder.DropCheckConstraint(
            name: "ck_evidence_collection_signal",
            table: "evidence_collections");

        migrationBuilder.DropIndex(
            name: "ix_evidence_workspace_id_investigation_id_evidence_request_id",
            table: "evidence");

        migrationBuilder.DropCheckConstraint(
            name: "ck_evidence_signal",
            table: "evidence");

        migrationBuilder.DropCheckConstraint(
            name: "ck_analysis_request_purpose",
            table: "analysis_requests");

        migrationBuilder.DropColumn(
            name: "ai_evidence_requests_enabled",
            table: "workspaces");

        migrationBuilder.DropColumn(
            name: "evidence_request_id",
            table: "evidence");

        migrationBuilder.DropColumn(
            name: "purpose",
            table: "analysis_requests");

        migrationBuilder.AddCheckConstraint(
            name: "ck_evidence_collection_signal",
            table: "evidence_collections",
            sql: "signal IN ('RequestRate', 'ErrorRate', 'Latency', 'ErrorLogs')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_evidence_signal",
            table: "evidence",
            sql: "signal IN ('RequestRate', 'ErrorRate', 'Latency', 'ErrorLogs')");
    }
}
