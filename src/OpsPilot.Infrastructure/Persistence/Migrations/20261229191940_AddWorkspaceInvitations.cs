using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229191940_AddWorkspaceInvitations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "workspace_invitations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                normalized_email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                role = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                code_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                invited_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_workspace_invitations", x => x.id);
                table.CheckConstraint("ck_workspace_invitation_role", "role IN ('Admin', 'Member', 'Viewer')");
                table.ForeignKey(
                    name: "fk_workspace_invitations_users_invited_by_user_id",
                    column: x => x.invited_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_workspace_invitations_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_workspace_invitations_code_hash",
            table: "workspace_invitations",
            column: "code_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_workspace_invitations_expires_at",
            table: "workspace_invitations",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_workspace_invitations_invited_by_user_id",
            table: "workspace_invitations",
            column: "invited_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_workspace_invitations_workspace_id_normalized_email",
            table: "workspace_invitations",
            columns: new[] { "workspace_id", "normalized_email" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "workspace_invitations");
    }
}
