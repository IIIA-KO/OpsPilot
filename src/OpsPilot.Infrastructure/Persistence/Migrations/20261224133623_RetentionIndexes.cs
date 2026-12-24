using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261224133623_RetentionIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_finished",
            table: "background_jobs",
            column: "completed_at",
            filter: "completed_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_audit_events_created_at",
            table: "audit_events",
            column: "created_at");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_background_jobs_finished",
            table: "background_jobs");

        migrationBuilder.DropIndex(
            name: "ix_audit_events_created_at",
            table: "audit_events");
    }
}
