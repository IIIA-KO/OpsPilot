using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class WorkspaceConfiguration : IEntityTypeConfiguration<WorkspaceRecord>
{
    public void Configure(EntityTypeBuilder<WorkspaceRecord> builder)
    {
        builder.ToTable("workspaces");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Name).HasMaxLength(WorkspaceLimits.NameMaxLength);
        builder.Property(x => x.Slug).HasMaxLength(100);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.AIAnalysisEnabled).HasColumnName("ai_analysis_enabled").HasDefaultValue(false).IsConcurrencyToken();
        builder.Property(x => x.AIEvidenceRequestsEnabled).HasColumnName("ai_evidence_requests_enabled").HasDefaultValue(false).IsConcurrencyToken();
        builder.Property(x => x.DefaultAIProviderId).HasColumnName("default_ai_provider_id").IsConcurrencyToken();
        builder.HasOne<AIProviderConnection>()
            .WithMany()
            .HasForeignKey(x => new { x.Id, x.DefaultAIProviderId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.IsActive).HasDefaultValue(true).ValueGeneratedNever();
        builder.HasIndex(x => x.Slug).IsUnique();
    }
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<UserRecord>
{
    public void Configure(EntityTypeBuilder<UserRecord> builder)
    {
        builder.ToTable("users");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Email).HasMaxLength(320).IsRequired();
        builder.Property(x => x.UserName).HasMaxLength(320).IsRequired();
        builder.Property(x => x.NormalizedEmail).HasMaxLength(320).IsRequired();
        builder.Property(x => x.NormalizedUserName).HasMaxLength(320).IsRequired();
        builder.Property(x => x.SecurityStamp).IsRequired();
        builder.Property(x => x.ConcurrencyStamp).IsRequired().IsConcurrencyToken();
        builder.Property(x => x.DisplayName).HasMaxLength(150);
        builder.Property(x => x.ExternalSubject).HasMaxLength(255);
        builder.Property(x => x.IsActive).HasDefaultValue(true).ValueGeneratedNever();
        builder.HasIndex(x => x.NormalizedEmail).IsUnique();
        builder.HasIndex(x => x.NormalizedUserName).IsUnique();
        builder.HasIndex(x => x.ExternalSubject).IsUnique().HasFilter("external_subject IS NOT NULL");
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<MembershipRecord>
{
    public void Configure(EntityTypeBuilder<MembershipRecord> builder)
    {
        builder.ToTable("workspace_memberships", table =>
            table.HasCheckConstraint("ck_workspace_membership_role", CheckConstraints.OneOf<WorkspaceRole>("role")));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Role).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(x => new { x.WorkspaceId, x.UserId }).IsUnique();
        builder.HasOne<WorkspaceRecord>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
