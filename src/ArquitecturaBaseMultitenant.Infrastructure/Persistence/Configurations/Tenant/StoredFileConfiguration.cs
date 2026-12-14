using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

internal sealed class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("StoredFiles", Schemas.Tenant);
        builder.HasKey(file => new { file.TenantId, file.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(file => file.TenantId).OnDelete(DeleteBehavior.Restrict);
        StoredFileMapping.Configure(builder, ProtectedTextScope.Organization);
        builder.HasIndex(file => new { file.TenantId, file.ReleasedAtUtc, file.Id }).HasDatabaseName("IX_StoredFiles_ReleasedRetryable").HasFilter("\"ReleasedAtUtc\" IS NOT NULL AND \"CleanupAttempts\" < 10");
        builder.HasIndex(file => new { file.TenantId, file.StorageKey }).IsUnique();
        builder.HasIndex(file => new { file.TenantId, file.ThumbnailKey }).IsUnique().HasFilter("\"ThumbnailKey\" IS NOT NULL");
    }
}

internal static class StoredFileMapping
{
    private const string FileNamePurpose = "ArquitecturaBaseMultitenant.Files.FileName.v1";

    public static void Configure<T>(EntityTypeBuilder<T> builder, ProtectedTextScope scope) where T : StoredFileBase
    {
        builder.Property(file => file.Use).HasMaxLength(TextLimits.FileUse).IsRequired();
        builder.Property(file => file.StorageKey).HasMaxLength(TextLimits.StorageKey).IsRequired();
        builder.Property(file => file.ThumbnailKey).HasMaxLength(TextLimits.StorageKey);
        builder.Property(file => file.FileName).HasColumnType("bytea").IsRequired()
            .HasConversion(value => ScopedProtectedText.Protect(FileNamePurpose, scope, value)!,
                value => ScopedProtectedText.Unprotect(FileNamePurpose, scope, value) ?? string.Empty);
        builder.Property(file => file.MediaType).HasMaxLength(TextLimits.FileMediaType).IsRequired();
        builder.Property(file => file.Sha256).HasMaxLength(TextLimits.FileSha256).IsRequired();
        // La versión anterior inserta sin la columna.
        builder.Property(file => file.CleanupAttempts).HasDefaultValue(0);
    }
}
