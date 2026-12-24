using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEventRecord>
{
    public const int ActionMaxLength = 100;
    public const int ResourceTypeMaxLength = 100;
    public const int UserAgentMaxLength = 500;

    public void Configure(EntityTypeBuilder<AuditEventRecord> builder)
    {
        builder.ToTable("audit_events", table =>
        {
            table.HasCheckConstraint("ck_audit_actor_type", CheckConstraints.OneOf<AuditActorType>("actor_type"));
            table.HasCheckConstraint("ck_audit_outcome", CheckConstraints.OneOf<AuditOutcome>("outcome"));
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ActorType).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Action).HasMaxLength(ActionMaxLength);
        builder.Property(x => x.ResourceType).HasMaxLength(ResourceTypeMaxLength);
        builder.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Metadata).HasColumnType("jsonb");
        builder.Property(x => x.UserAgent).HasMaxLength(UserAgentMaxLength);
        builder.HasIndex(x => new { x.WorkspaceId, x.CreatedAt }).IsDescending(false, true);
        builder.HasIndex(x => x.CreatedAt);
    }
}
