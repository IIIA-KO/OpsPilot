using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class KnownDeviceConfiguration : IEntityTypeConfiguration<KnownDeviceRecord>
{
    public void Configure(EntityTypeBuilder<KnownDeviceRecord> builder)
    {
        builder.ToTable("known_devices");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.FailedPasswordChecks).HasDefaultValue(0).ValueGeneratedNever();
        builder.HasIndex(x => x.KeyHash).IsUnique();
        builder.HasIndex(x => x.UserId);
        builder.HasIndex(x => x.ExpiresAt);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
