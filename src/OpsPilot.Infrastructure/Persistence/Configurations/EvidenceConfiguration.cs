using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class EvidenceItemConfiguration : IEntityTypeConfiguration<EvidenceItem>
{
    public void Configure(EntityTypeBuilder<EvidenceItem> builder)
    {
        builder.ToTable("evidence", table =>
        {
            table.HasCheckConstraint("ck_evidence_type", CheckConstraints.OneOf<EvidenceType>("evidence_type"));
            table.HasCheckConstraint("ck_evidence_signal", CheckConstraints.OneOf<EvidenceSignal>("signal"));
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.WorkspaceId);
        builder.Property(x => x.InvestigationId);
        builder.Property(x => x.SourceIntegrationId);
        builder.Property(x => x.Type).HasColumnName("evidence_type").HasConversion<string>().HasMaxLength(40);
        builder.Property(x => x.Signal).HasConversion<string>().HasMaxLength(40);
        builder.Property(x => x.Source).HasMaxLength(EvidenceItem.SourceMaxLength).IsRequired();
        builder.Property(x => x.Summary).HasMaxLength(EvidenceItem.SummaryMaxLength);
        builder.Property(x => x.Content).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.ContentHash).HasMaxLength(EvidenceItem.ContentHashMaxLength).IsRequired();
        builder.Property(x => x.EventTimestamp);
        builder.Property(x => x.CollectedAt);
        builder.Property(x => x.CreatedAt);
        builder.Property(x => x.RequestId).HasColumnName("evidence_request_id");

        builder.HasIndex(x => new { x.WorkspaceId, x.InvestigationId, x.CollectedAt });
        builder.HasOne<EvidenceRequest>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId, x.RequestId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.InvestigationId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Investigation>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Integration>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.SourceIntegrationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EvidenceRequestConfiguration : IEntityTypeConfiguration<EvidenceRequest>
{
    public void Configure(EntityTypeBuilder<EvidenceRequest> builder)
    {
        builder.ToTable("evidence_requests", table =>
        {
            table.HasCheckConstraint("ck_evidence_request_outcome", CheckConstraints.OneOf<EvidenceRequestOutcome>("outcome"));
            table.HasCheckConstraint("ck_evidence_request_error", "outcome NOT IN ('Failed', 'Rejected') OR error_code IS NOT NULL");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.WorkspaceId);
        builder.Property(x => x.InvestigationId);
        // No foreign key: finished jobs are deleted earlier than the evidence.
        builder.Property(x => x.JobId);
        builder.Property(x => x.Round);
        builder.Property(x => x.Position);
        // No check of the values: a rejected request keeps what the AI wrote.
        builder.Property(x => x.Signal).HasMaxLength(EvidenceRequest.SignalMaxLength);
        builder.Property(x => x.ServiceName).HasMaxLength(EvidenceRequest.ServiceNameMaxLength);
        builder.Property(x => x.From).HasColumnName("range_from");
        builder.Property(x => x.To).HasColumnName("range_to");
        builder.Property(x => x.Reason).HasMaxLength(EvidenceRequest.ReasonMaxLength);
        builder.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.ErrorCode).HasMaxLength(EvidenceCollection.ErrorCodeMaxLength);
        builder.Property(x => x.ErrorMessage).HasMaxLength(EvidenceCollection.ErrorMessageMaxLength);
        builder.Property(x => x.Query).HasMaxLength(EvidenceCollection.QueryMaxLength);
        builder.Property(x => x.ItemCount);
        builder.Property(x => x.WithheldCount);
        builder.Property(x => x.IsTruncated);
        builder.Property(x => x.CoveredUntil);
        builder.Property(x => x.CreatedAt);

        builder.HasIndex(x => new { x.WorkspaceId, x.InvestigationId, x.Round, x.Position }).IsUnique();
        builder.HasOne<Investigation>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EvidenceCollectionConfiguration : IEntityTypeConfiguration<EvidenceCollection>
{
    public void Configure(EntityTypeBuilder<EvidenceCollection> builder)
    {
        builder.ToTable("evidence_collections", table =>
        {
            table.HasCheckConstraint("ck_evidence_collection_signal", CheckConstraints.OneOf<EvidenceSignal>("signal"));
            table.HasCheckConstraint("ck_evidence_collection_outcome", CheckConstraints.OneOf<CollectionOutcome>("outcome"));
            table.HasCheckConstraint("ck_evidence_collection_error", "(outcome = 'Failed') = (error_code IS NOT NULL)");
        });

        builder.HasKey(x => new { x.WorkspaceId, x.InvestigationId, x.IntegrationId, x.Signal });
        builder.Property(x => x.Signal).HasConversion<string>().HasMaxLength(40);
        builder.Property(x => x.Source).HasMaxLength(EvidenceItem.SourceMaxLength).IsRequired();
        builder.Property(x => x.JobId);
        builder.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.ErrorCode).HasMaxLength(EvidenceCollection.ErrorCodeMaxLength);
        builder.Property(x => x.ErrorMessage).HasMaxLength(EvidenceCollection.ErrorMessageMaxLength);
        builder.Property(x => x.Query).HasMaxLength(EvidenceCollection.QueryMaxLength);
        builder.Property(x => x.ItemCount);
        builder.Property(x => x.WithheldCount);
        builder.Property(x => x.IsTruncated);
        builder.Property(x => x.CollectedAt);

        builder.HasOne<Investigation>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Integration>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.IntegrationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
