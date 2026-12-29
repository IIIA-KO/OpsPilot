using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal sealed class SetupCodeConfiguration : IEntityTypeConfiguration<SetupCodeRecord>
{
    public void Configure(EntityTypeBuilder<SetupCodeRecord> builder)
    {
        builder.ToTable("setup_codes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasIndex(x => x.CodeHash).IsUnique();
    }
}
