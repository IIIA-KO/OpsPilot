using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229160509_ReportedImpactAndRcaFormat : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "open_questions",
            table: "rca_documents",
            type: "text",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(10000)",
            oldMaxLength: 10000);

        migrationBuilder.AlterColumn<string>(
            name: "impact",
            table: "rca_documents",
            type: "text",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(10000)",
            oldMaxLength: 10000);

        migrationBuilder.AddColumn<string>(
            name: "actions",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "cause_chain",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "investigation",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "problem",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "remediations",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "resources",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "impact",
            table: "investigations",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);

        // The new sections take over the old text. The new revision and the lost approval stop a page that was opened before.
        migrationBuilder.Sql("""
            UPDATE rca_documents SET
                problem = summary,
                cause_chain = concat_ws(E'\n\n', nullif(timeline, ''), nullif(cause, '')),
                remediations = fixes,
                investigation = concat_ws(E'\n\n',
                    nullif(findings, ''),
                    E'Other causes considered:\n' || nullif(other_causes, ''),
                    E'Next checks:\n' || nullif(next_steps, '')),
                revision = revision + 1,
                status = 'Draft',
                approved_by_user_id = NULL,
                approved_at = NULL;
            """);

        migrationBuilder.DropColumn(
            name: "cause",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "findings",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "fixes",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "next_steps",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "other_causes",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "summary",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "timeline",
            table: "rca_documents");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "open_questions",
            table: "rca_documents",
            type: "character varying(10000)",
            maxLength: 10000,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text");

        migrationBuilder.AlterColumn<string>(
            name: "impact",
            table: "rca_documents",
            type: "character varying(10000)",
            maxLength: 10000,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text");

        migrationBuilder.AddColumn<string>(
            name: "cause",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "findings",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "fixes",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "next_steps",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "other_causes",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "summary",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "timeline",
            table: "rca_documents",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.Sql("""
            UPDATE rca_documents SET
                summary = problem,
                cause = cause_chain,
                fixes = concat_ws(E'\n\n', nullif(actions, ''), nullif(remediations, '')),
                findings = concat_ws(E'\n\n', nullif(investigation, ''), nullif(resources, ''));
            """);

        migrationBuilder.DropColumn(
            name: "actions",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "cause_chain",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "investigation",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "problem",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "remediations",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "resources",
            table: "rca_documents");

        migrationBuilder.DropColumn(
            name: "impact",
            table: "investigations");
    }
}
