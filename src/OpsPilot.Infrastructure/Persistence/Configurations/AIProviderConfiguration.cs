using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class AIProviderConfiguration : IEntityTypeConfiguration<AIProviderConnection>
{
    public void Configure(EntityTypeBuilder<AIProviderConnection> builder)
    {
        builder.ToTable("ai_providers", table =>
        {
            table.HasCheckConstraint("ck_ai_provider_kind", CheckConstraints.OneOf<AIProviderKind>("kind"));
            table.HasCheckConstraint(
                "ck_ai_provider_api_key",
                "(encrypted_api_key IS NULL) = (encryption_key_version IS NULL)"
            );
            table.HasCheckConstraint(
                "ck_ai_provider_consent",
                "(consented_at IS NULL) = (consented_by_user_id IS NULL)"
            );
            table.HasCheckConstraint(
                "ck_ai_provider_deleted",
                "deleted_at IS NULL OR (encrypted_api_key IS NULL AND consented_at IS NULL)"
            );
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.WorkspaceId);
        builder.Property(x => x.Name).HasMaxLength(AIProviderConnection.NameMaxLength).IsRequired();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(50);
        builder.Property(x => x.BaseUrl).HasMaxLength(HttpEndpoint.MaxLength).IsRequired();
        builder.Property(x => x.Model).HasMaxLength(AIProviderConnection.ModelMaxLength).IsRequired();
        builder.Property(x => x.ConsentedAt);
        builder.Property(x => x.ConsentedByUserId);
        builder.Property(x => x.LastValidatedAt);
        builder.Property(x => x.CreatedAt);
        builder.Property(x => x.UpdatedAt);
        builder.Property(x => x.DeletedAt);
        builder.Ignore(x => x.ApiKey);
        builder.Property<byte[]?>("_encryptedApiKey").HasColumnName("encrypted_api_key");
        builder.Property<string?>("_encryptionKeyVersion")
            .HasColumnName("encryption_key_version")
            .HasMaxLength(ProtectedCredentials.KeyVersionMaxLength);
        builder.ComplexProperty(x => x.Limits, limits =>
        {
            limits.IsRequired();
            limits.Property(x => x.TimeoutSeconds).HasColumnName("timeout_seconds");
            limits.Property(x => x.MaximumInputTokens).HasColumnName("maximum_input_tokens");
            limits.Property(x => x.MaximumOutputTokens).HasColumnName("maximum_output_tokens");
        });

        builder.Property<uint>("Version").HasColumnName("xmin").HasColumnType("xid").IsRowVersion();

        builder.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
        builder.HasIndex(x => new { x.WorkspaceId, x.Name }).IsUnique().HasFilter("deleted_at IS NULL");
        builder.HasOne<WorkspaceRecord>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.ConsentedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
