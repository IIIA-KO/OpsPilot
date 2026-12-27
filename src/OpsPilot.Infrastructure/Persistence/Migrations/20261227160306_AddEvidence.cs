using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261227160306_AddEvidence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "service_name",
            table: "investigations",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "evidence",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                investigation_id = table.Column<Guid>(type: "uuid", nullable: false),
                source_integration_id = table.Column<Guid>(type: "uuid", nullable: true),
                evidence_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                signal = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                content = table.Column<string>(type: "jsonb", nullable: false),
                content_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                event_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                collected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_evidence", x => x.id);
                table.CheckConstraint("ck_evidence_signal", "signal IN ('RequestRate', 'ErrorRate', 'Latency', 'ErrorLogs')");
                table.CheckConstraint("ck_evidence_type", "evidence_type IN ('Log', 'Metric', 'Trace', 'Event', 'Context')");
                table.ForeignKey(
                    name: "fk_evidence_integrations_workspace_id_source_integration_id",
                    columns: x => new { x.workspace_id, x.source_integration_id },
                    principalTable: "integrations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_evidence_investigations_workspace_id_investigation_id",
                    columns: x => new { x.workspace_id, x.investigation_id },
                    principalTable: "investigations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "evidence_collections",
            columns: table => new
            {
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                investigation_id = table.Column<Guid>(type: "uuid", nullable: false),
                integration_id = table.Column<Guid>(type: "uuid", nullable: false),
                signal = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                error_message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                query = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                item_count = table.Column<int>(type: "integer", nullable: false),
                withheld_count = table.Column<int>(type: "integer", nullable: false),
                is_truncated = table.Column<bool>(type: "boolean", nullable: false),
                collected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_evidence_collections", x => new { x.workspace_id, x.investigation_id, x.integration_id, x.signal });
                table.CheckConstraint("ck_evidence_collection_error", "(outcome = 'Failed') = (error_code IS NOT NULL)");
                table.CheckConstraint("ck_evidence_collection_outcome", "outcome IN ('Collected', 'NoData', 'Failed')");
                table.CheckConstraint("ck_evidence_collection_signal", "signal IN ('RequestRate', 'ErrorRate', 'Latency', 'ErrorLogs')");
                table.ForeignKey(
                    name: "fk_evidence_collections_integrations_workspace_id_integration_",
                    columns: x => new { x.workspace_id, x.integration_id },
                    principalTable: "integrations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_evidence_collections_investigations_workspace_id_investigat",
                    columns: x => new { x.workspace_id, x.investigation_id },
                    principalTable: "investigations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_evidence_workspace_id_investigation_id_collected_at",
            table: "evidence",
            columns: new[] { "workspace_id", "investigation_id", "collected_at" });

        migrationBuilder.CreateIndex(
            name: "ix_evidence_workspace_id_source_integration_id",
            table: "evidence",
            columns: new[] { "workspace_id", "source_integration_id" });

        migrationBuilder.CreateIndex(
            name: "ix_evidence_collections_workspace_id_integration_id",
            table: "evidence_collections",
            columns: new[] { "workspace_id", "integration_id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "evidence");

        migrationBuilder.DropTable(
            name: "evidence_collections");

        migrationBuilder.DropColumn(
            name: "service_name",
            table: "investigations");
    }
}
