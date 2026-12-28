using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261227180806_AddAnalysis : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "ai_analysis_enabled",
            table: "workspaces",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "analysis_requests",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                investigation_id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                context = table.Column<string>(type: "text", nullable: false),
                evidence_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                prompt_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                provider = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_analysis_requests", x => x.id);
                table.ForeignKey(
                    name: "fk_analysis_requests_investigations_workspace_id_investigation",
                    columns: x => new { x.workspace_id, x.investigation_id },
                    principalTable: "investigations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "investigation_results",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                investigation_id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                schema_version = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                content = table.Column<string>(type: "jsonb", nullable: false),
                input_tokens = table.Column<int>(type: "integer", nullable: true),
                output_tokens = table.Column<int>(type: "integer", nullable: true),
                duration_ms = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                prompt_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                provider = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_investigation_results", x => x.id);
                table.CheckConstraint("ck_investigation_result_version", "version >= 1");
                table.ForeignKey(
                    name: "fk_investigation_results_investigations_workspace_id_investiga",
                    columns: x => new { x.workspace_id, x.investigation_id },
                    principalTable: "investigations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_analysis_requests_workspace_id_investigation_id_created_at",
            table: "analysis_requests",
            columns: new[] { "workspace_id", "investigation_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_investigation_results_workspace_id_investigation_id_version",
            table: "investigation_results",
            columns: new[] { "workspace_id", "investigation_id", "version" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "analysis_requests");

        migrationBuilder.DropTable(
            name: "investigation_results");

        migrationBuilder.DropColumn(
            name: "ai_analysis_enabled",
            table: "workspaces");
    }
}
