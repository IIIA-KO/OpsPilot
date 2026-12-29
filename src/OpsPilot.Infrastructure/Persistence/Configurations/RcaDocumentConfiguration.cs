using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.RcaDocuments;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class RcaDocumentConfiguration : IEntityTypeConfiguration<RcaDocument>
{
    public void Configure(EntityTypeBuilder<RcaDocument> builder)
    {
        builder.ToTable("rca_documents", table =>
        {
            table.HasCheckConstraint("ck_rca_document_status", CheckConstraints.OneOf<RcaDocumentStatus>("status"));
            table.HasCheckConstraint("ck_rca_document_revision", "revision >= 1");
            table.HasCheckConstraint(
                "ck_rca_document_approval",
                "(status = 'Approved') = (approved_at IS NOT NULL) AND (approved_at IS NULL) = (approved_by_user_id IS NULL)"
            );
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.WorkspaceId);
        builder.Property(x => x.InvestigationId);
        builder.Property(x => x.ResultVersion);
        builder.ComplexProperty(x => x.Sections, sections =>
        {
            sections.IsRequired();
            sections.Property(x => x.Problem).HasColumnName("problem");
            sections.Property(x => x.Resources).HasColumnName("resources");
            sections.Property(x => x.CauseChain).HasColumnName("cause_chain");
            sections.Property(x => x.Impact).HasColumnName("impact");
            sections.Property(x => x.Actions).HasColumnName("actions");
            sections.Property(x => x.Remediations).HasColumnName("remediations");
            sections.Property(x => x.Investigation).HasColumnName("investigation");
            sections.Property(x => x.OpenQuestions).HasColumnName("open_questions");
        });
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Revision);
        builder.Property(x => x.CreatedByUserId);
        builder.Property(x => x.CreatedAt);
        builder.Property(x => x.UpdatedByUserId);
        builder.Property(x => x.UpdatedAt);
        builder.Property(x => x.ApprovedByUserId);
        builder.Property(x => x.ApprovedAt);
        builder.Property<uint>("Version").HasColumnName("xmin").HasColumnType("xid").IsRowVersion();

        builder.HasIndex(x => new { x.WorkspaceId, x.InvestigationId }).IsUnique();
        builder.HasOne<Investigation>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.ApprovedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
