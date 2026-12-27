using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261225110028_AddIntegrations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "integrations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                provider_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                base_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                last_validated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                encrypted_credentials = table.Column<byte[]>(type: "bytea", nullable: true),
                encryption_key_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                configuration = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_integrations", x => x.id);
                table.UniqueConstraint("ak_integrations_workspace_id_id", x => new { x.workspace_id, x.id });
                table.CheckConstraint("ck_integration_credentials", "(encrypted_credentials IS NULL) = (encryption_key_version IS NULL)");
                table.CheckConstraint("ck_integration_provider", "provider_type IN ('Prometheus', 'Loki')");
                table.CheckConstraint("ck_integration_status", "status IN ('Pending', 'Active', 'Disabled', 'Error')");
                table.ForeignKey(
                    name: "fk_integrations_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "investigation_integrations",
            columns: table => new
            {
                investigation_id = table.Column<Guid>(type: "uuid", nullable: false),
                integration_id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_investigation_integrations", x => new { x.investigation_id, x.integration_id });
                table.ForeignKey(
                    name: "fk_investigation_integrations_integration",
                    columns: x => new { x.workspace_id, x.integration_id },
                    principalTable: "integrations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_investigation_integrations_investigations_workspace_id_inve",
                    columns: x => new { x.workspace_id, x.investigation_id },
                    principalTable: "investigations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_integrations_workspace_id_name",
            table: "integrations",
            columns: new[] { "workspace_id", "name" },
            unique: true,
            filter: "deleted_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_investigation_integrations_workspace_id_integration_id",
            table: "investigation_integrations",
            columns: new[] { "workspace_id", "integration_id" });

        migrationBuilder.CreateIndex(
            name: "ix_investigation_integrations_workspace_id_investigation_id",
            table: "investigation_integrations",
            columns: new[] { "workspace_id", "investigation_id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "investigation_integrations");

        migrationBuilder.DropTable(
            name: "integrations");
    }
}
