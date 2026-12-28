using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class AnalysisRequestConfiguration : IEntityTypeConfiguration<AnalysisRequest>
{
    public void Configure(EntityTypeBuilder<AnalysisRequest> builder)
    {
        builder.ToTable("analysis_requests");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.WorkspaceId);
        builder.Property(x => x.InvestigationId);
        builder.Property(x => x.JobId);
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
        builder.Property(x => x.CreatedAt);

        builder.HasIndex(x => new { x.WorkspaceId, x.InvestigationId, x.Version }).IsUnique();
        builder.HasOne<Investigation>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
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
    }
}
