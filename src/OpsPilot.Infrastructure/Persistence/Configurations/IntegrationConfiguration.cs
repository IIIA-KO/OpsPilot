using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class IntegrationConfiguration : IEntityTypeConfiguration<Integration>
{
    public void Configure(EntityTypeBuilder<Integration> builder)
    {
        builder.ToTable("integrations", table =>
        {
            table.HasCheckConstraint("ck_integration_status", CheckConstraints.OneOf<IntegrationStatus>("status"));
            table.HasCheckConstraint(
                "ck_integration_provider",
                CheckConstraints.OneOf<IntegrationProviderType>("provider_type")
            );
            table.HasCheckConstraint(
                "ck_integration_credentials",
                "(encrypted_credentials IS NULL) = (encryption_key_version IS NULL)"
            );
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.WorkspaceId);
        builder.Property(x => x.Name).HasMaxLength(Integration.NameMaxLength).IsRequired();
        builder.Property(x => x.ProviderType).HasConversion<string>().HasMaxLength(50);
        builder.Property(x => x.BaseUrl).HasMaxLength(HttpEndpoint.MaxLength).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.LastValidatedAt);
        builder.Property(x => x.CreatedAt);
        builder.Property(x => x.UpdatedAt);
        builder.Property(x => x.DeletedAt);
        builder.Ignore(x => x.Credentials);
        builder.Property<byte[]?>("_encryptedCredentials").HasColumnName("encrypted_credentials");
        builder.Property<string?>("_encryptionKeyVersion")
            .HasColumnName("encryption_key_version")
            .HasMaxLength(ProtectedCredentials.KeyVersionMaxLength);
        builder.ComplexProperty(x => x.Settings, settings =>
        {
            settings.IsRequired();
            settings.ToJson("configuration");
            settings.Property(x => x.TimeoutSeconds).HasJsonPropertyName("timeoutSeconds");
            settings.Property(x => x.ServiceLabel).HasJsonPropertyName("serviceLabel");
        });

        builder.Property<uint>("Version").HasColumnName("xmin").HasColumnType("xid").IsRowVersion();

        builder.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
        builder.HasIndex(x => new { x.WorkspaceId, x.Name }).IsUnique().HasFilter("deleted_at IS NULL");
        builder.HasOne<WorkspaceRecord>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InvestigationIntegrationConfiguration : IEntityTypeConfiguration<InvestigationIntegration>
{
    public const string IntegrationForeignKey = "fk_investigation_integrations_integration";

    public void Configure(EntityTypeBuilder<InvestigationIntegration> builder)
    {
        builder.ToTable("investigation_integrations");
        builder.HasKey(x => new { x.InvestigationId, x.IntegrationId });
        builder.Property(x => x.WorkspaceId);
        builder.HasOne<Investigation>()
            .WithMany(x => x.Integrations)
            .HasForeignKey(x => new { x.WorkspaceId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Integration>()
            .WithMany()
            .HasForeignKey(x => new { x.WorkspaceId, x.IntegrationId })
            .HasPrincipalKey(x => new { x.WorkspaceId, x.Id })
            .HasConstraintName(IntegrationForeignKey)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
