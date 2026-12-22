using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records", table =>
            table.HasCheckConstraint("ck_idempotency_expiration", "expires_at > created_at"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.OperationName).HasMaxLength(150);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(255);
        builder.Property(x => x.RequestHash).HasMaxLength(128);
        builder.HasIndex(x => new { x.WorkspaceId, x.UserId, x.OperationName, x.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("ux_idempotency_records_scope");
        builder.HasIndex(x => x.ExpiresAt);
        builder.HasOne<WorkspaceRecord>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
