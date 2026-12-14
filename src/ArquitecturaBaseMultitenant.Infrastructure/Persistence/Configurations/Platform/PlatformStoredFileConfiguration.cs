using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

internal sealed class PlatformStoredFileConfiguration : IEntityTypeConfiguration<PlatformStoredFile>
{
    public void Configure(EntityTypeBuilder<PlatformStoredFile> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("PlatformStoredFiles", Schemas.Platform);
        builder.HasKey(file => file.Id);
        StoredFileMapping.Configure(builder, ProtectedTextScope.Platform);
        builder.HasIndex(file => new { file.ReleasedAtUtc, file.Id }).HasDatabaseName("IX_PlatformStoredFiles_ReleasedRetryable").HasFilter("\"ReleasedAtUtc\" IS NOT NULL AND \"CleanupAttempts\" < 10");
        builder.HasIndex(file => file.StorageKey).IsUnique();
        builder.HasIndex(file => file.ThumbnailKey).IsUnique().HasFilter("\"ThumbnailKey\" IS NOT NULL");
    }
}
