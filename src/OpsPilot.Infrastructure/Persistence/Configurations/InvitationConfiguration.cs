using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Domain.Accounts;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class InvitationConfiguration : IEntityTypeConfiguration<InvitationRecord>
{
    public void Configure(EntityTypeBuilder<InvitationRecord> builder)
    {
        builder.ToTable("workspace_invitations", table => table.HasCheckConstraint(
            "ck_workspace_invitation_role",
            "role IN ('Admin', 'Member', 'Viewer')"
        ));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Email).HasMaxLength(AccountLimits.EmailMaxLength);
        builder.Property(x => x.NormalizedEmail).HasMaxLength(AccountLimits.EmailMaxLength);
        builder.Property(x => x.Role).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(x => x.CodeHash).IsUnique();
        builder.HasIndex(x => new { x.WorkspaceId, x.NormalizedEmail }).IsUnique();
        builder.HasIndex(x => x.ExpiresAt);
        builder.HasOne<WorkspaceRecord>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.InvitedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
