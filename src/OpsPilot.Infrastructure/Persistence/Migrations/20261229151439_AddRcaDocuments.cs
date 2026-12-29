using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229151439_AddRcaDocuments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "rca_documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                investigation_id = table.Column<Guid>(type: "uuid", nullable: false),
                result_version = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false),
                created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                cause = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                findings = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                fixes = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                impact = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                next_steps = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                open_questions = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                other_causes = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                summary = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                timeline = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rca_documents", x => x.id);
                table.CheckConstraint("ck_rca_document_approval", "(status = 'Approved') = (approved_at IS NOT NULL) AND (approved_at IS NULL) = (approved_by_user_id IS NULL)");
                table.CheckConstraint("ck_rca_document_revision", "revision >= 1");
                table.CheckConstraint("ck_rca_document_status", "status IN ('Draft', 'Approved')");
                table.ForeignKey(
                    name: "fk_rca_documents_investigations_workspace_id_investigation_id",
                    columns: x => new { x.workspace_id, x.investigation_id },
                    principalTable: "investigations",
                    principalColumns: new[] { "workspace_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_rca_documents_users_approved_by_user_id",
                    column: x => x.approved_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_rca_documents_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_rca_documents_users_updated_by_user_id",
                    column: x => x.updated_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_rca_documents_approved_by_user_id",
            table: "rca_documents",
            column: "approved_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_rca_documents_created_by_user_id",
            table: "rca_documents",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_rca_documents_updated_by_user_id",
            table: "rca_documents",
            column: "updated_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_rca_documents_workspace_id_investigation_id",
            table: "rca_documents",
            columns: new[] { "workspace_id", "investigation_id" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "rca_documents");
    }
}
