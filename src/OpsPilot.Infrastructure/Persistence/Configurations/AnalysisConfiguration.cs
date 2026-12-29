using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class AnalysisRequestConfiguration : IEntityTypeConfiguration<AnalysisRequest>
{
    public void Configure(EntityTypeBuilder<AnalysisRequest> builder)
    {
        builder.ToTable("analysis_requests", table =>
            table.HasCheckConstraint("ck_analysis_request_purpose", CheckConstraints.OneOf<AnalysisRequestPurpose>("purpose")));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.WorkspaceId);
        builder.Property(x => x.InvestigationId);
        builder.Property(x => x.JobId);
        builder.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(30).HasDefaultValue(AnalysisRequestPurpose.Analysis);
        builder.ComplexProperty(x => x.Origin, AnalysisOriginColumns.Configure);
        // Text and not jsonb, which would change the spaces and the order of what was sent.
        builder.Property(x => x.Context).HasColumnType("text").IsRequired();
        builder.PrimitiveCollection(x => x.EvidenceIds);
        builder.Property(x => x.CreatedAt);

        builder.HasIndex(x => new { x.WorkspaceId, x.InvestigationId, x.CreatedAt });
        builder.HasOne<Investigation>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InvestigationResultConfiguration : IEntityTypeConfiguration<InvestigationResult>
{
    public void Configure(EntityTypeBuilder<InvestigationResult> builder)
    {
        builder.ToTable("investigation_results", table =>
            table.HasCheckConstraint("ck_investigation_result_version", "version >= 1"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.WorkspaceId);
        builder.Property(x => x.InvestigationId);
        builder.Property(x => x.Version);
        builder.ComplexProperty(x => x.Origin, AnalysisOriginColumns.Configure);
        builder.Property(x => x.SchemaVersion).HasMaxLength(InvestigationResult.SchemaVersionMaxLength).IsRequired();
        builder.Property(x => x.Content).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.InputTokens);
        builder.Property(x => x.OutputTokens);
        builder.Property(x => x.DurationMilliseconds).HasColumnName("duration_ms");
        builder.Property(x => x.IncludedEvidenceCount);
        builder.Property(x => x.TotalEvidenceCount);
        builder.Property(x => x.CreatedAt);

        builder.HasIndex(x => new { x.WorkspaceId, x.InvestigationId, x.Version }).IsUnique();
        builder.HasOne<Investigation>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AnalysisRunConfiguration : IEntityTypeConfiguration<AnalysisRun>
{
    public void Configure(EntityTypeBuilder<AnalysisRun> builder)
    {
        builder.ToTable("analysis_runs", table =>
        {
            table.HasCheckConstraint("ck_analysis_run_status", CheckConstraints.OneOf<AnalysisRunStatus>("status"));
            table.HasCheckConstraint("ck_analysis_run_result", "(status = 'Completed') = (result_version IS NOT NULL)");
            table.HasCheckConstraint("ck_analysis_run_failure", "(status = 'Failed') = (failure_code IS NOT NULL)");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.WorkspaceId);
        builder.Property(x => x.InvestigationId);
        // No foreign key: finished jobs are deleted earlier than their runs.
        builder.Property(x => x.JobId);
        builder.Property(x => x.ProviderId).HasColumnName("ai_provider_id");
        builder.Property(x => x.ProviderName).HasColumnName("ai_provider_name").HasMaxLength(AnalysisRun.ProviderNameMaxLength).IsRequired();
        builder.Property(x => x.RequestedByUserId);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.ResultVersion);
        builder.Property(x => x.FailureCode).HasMaxLength(AnalysisRun.FailureCodeMaxLength);
        builder.Property(x => x.FailureMessage).HasMaxLength(AnalysisRun.FailureMessageMaxLength);
        builder.Property(x => x.CreatedAt);
        builder.Property(x => x.FinishedAt);

        builder.HasIndex(x => x.JobId).IsUnique();
        builder.HasIndex(x => new { x.WorkspaceId, x.InvestigationId, x.CreatedAt });
        builder.HasOne<Investigation>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AIProviderConnection>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.ProviderId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal static class AnalysisOriginColumns
{
    public static void Configure(ComplexPropertyBuilder<AnalysisOrigin> origin)
    {
        origin.IsRequired();
        origin.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(AnalysisOrigin.ProviderMaxLength);
        origin.Property(x => x.Model).HasColumnName("model").HasMaxLength(AnalysisOrigin.ModelMaxLength);
        origin.Property(x => x.PromptVersion).HasColumnName("prompt_version").HasMaxLength(AnalysisOrigin.PromptVersionMaxLength);
        origin.Property(x => x.ConnectionId).HasColumnName("ai_provider_id");
        origin.Property(x => x.ConnectionName).HasColumnName("ai_provider_name").HasMaxLength(AnalysisOrigin.ConnectionNameMaxLength);
    }
}
