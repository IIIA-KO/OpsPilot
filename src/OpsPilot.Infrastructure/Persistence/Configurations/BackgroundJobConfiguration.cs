using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Jobs;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class BackgroundJobConfiguration : IEntityTypeConfiguration<BackgroundJob>
{
    public void Configure(EntityTypeBuilder<BackgroundJob> builder)
    {
        builder.ToTable("background_jobs", table =>
        {
            table.HasCheckConstraint("ck_background_job_status", CheckConstraints.OneOf<BackgroundJobStatus>("status"));
            table.HasCheckConstraint(
                "ck_background_job_attempts",
                "attempts >= 0 AND max_attempts > 0 AND attempts <= max_attempts"
            );
            table.HasCheckConstraint(
                "ck_background_job_lease",
                "status <> 'Processing' OR (locked_by IS NOT NULL AND locked_until IS NOT NULL)"
            );
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.JobType).HasConversion<string>().HasMaxLength(50);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.LockedBy).HasMaxLength(BackgroundJob.LeaseTokenMaxLength);
        builder.Property(x => x.LastErrorCode).HasMaxLength(JobError.CodeMaxLength);
        builder.Property(x => x.LastErrorMessage).HasMaxLength(JobError.MessageMaxLength);

        builder.HasOne<Investigation>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.AIProviderId).HasColumnName("ai_provider_id");
        builder.HasOne<AIProviderConnection>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.AIProviderId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.InitiatedByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.InvestigationId)
            .HasDatabaseName("ux_background_jobs_active_investigation")
            .IsUnique()
            .HasFilter("status IN ('Pending', 'Processing')");
        builder.HasIndex(x => new { x.AvailableAt, x.CreatedAt })
            .HasDatabaseName("ix_background_jobs_pending")
            .HasFilter("status = 'Pending'");
        builder.HasIndex(x => x.LockedUntil)
            .HasDatabaseName("ix_background_jobs_expired_leases")
            .HasFilter("status = 'Processing'");
        builder.HasIndex(x => x.CompletedAt)
            .HasDatabaseName("ix_background_jobs_finished")
            .HasFilter("completed_at IS NOT NULL");
    }
}
