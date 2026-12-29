using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class InvestigationConfiguration : IEntityTypeConfiguration<Investigation>
{
    public void Configure(EntityTypeBuilder<Investigation> builder)
    {
        builder.ToTable("investigations", table =>
        {
            table.HasCheckConstraint("ck_investigation_status", CheckConstraints.OneOf<InvestigationStatus>("status"));
            table.HasCheckConstraint("ck_investigation_time_range", "incident_ended_at > incident_started_at");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.WorkspaceId);
        builder.Property(x => x.CreatedByUserId);
        builder.Property(x => x.Title).HasMaxLength(Investigation.TitleMaxLength).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(Investigation.DescriptionMaxLength);
        builder.Property(x => x.Impact).HasMaxLength(Investigation.ImpactMaxLength);
        builder.Property(x => x.ServiceName).HasMaxLength(Investigation.ServiceNameMaxLength);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.CreatedAt);
        builder.Property(x => x.UpdatedAt);
        builder.Property(x => x.StartedAt);
        builder.Property(x => x.CompletedAt);
        builder.Property(x => x.CancellationRequestedAt);
        builder.Property(x => x.MainResultVersion);

        builder.ComplexProperty(x => x.TimeRange, range =>
        {
            range.IsRequired();
            range.Property(x => x.From).HasColumnName("incident_started_at");
            range.Property(x => x.To).HasColumnName("incident_ended_at");
        });
        builder.ComplexProperty(x => x.Failure, failure =>
        {
            failure.Property(x => x.Code).HasColumnName("failure_code").HasMaxLength(InvestigationFailure.CodeMaxLength);
            failure.Property(x => x.Message).HasColumnName("failure_message").HasMaxLength(InvestigationFailure.MessageMaxLength);
        });

        builder.Property<uint>("Version").HasColumnName("xmin").HasColumnType("xid").IsRowVersion();

        builder.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
        builder.HasOne<WorkspaceRecord>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.WorkspaceId, x.CreatedAt }).IsDescending(false, true);
        builder.HasIndex(x => new { x.WorkspaceId, x.Status });
    }
}
