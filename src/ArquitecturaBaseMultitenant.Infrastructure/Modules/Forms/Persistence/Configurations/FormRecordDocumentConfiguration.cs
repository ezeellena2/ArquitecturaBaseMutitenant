using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormRecordDocumentConfiguration : IEntityTypeConfiguration<FormRecordDocument>
{
    public void Configure(EntityTypeBuilder<FormRecordDocument> builder)
    {
        builder.ToTable("FormRecordDocuments", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<FormRecord>().WithMany().HasForeignKey(row => new { row.TenantId, row.RecordId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormActionExecution>().WithMany().HasForeignKey(row => new { row.TenantId, row.ExecutionId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormPdfDesignRevision>().WithMany().HasForeignKey(row => new { row.TenantId, row.DesignId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.Culture).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.TimeZoneId).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.HasIndex(row => new { row.TenantId, row.ExecutionId, row.Culture }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.LocationAccountId }).HasFilter("\"LocationAccountId\" IS NOT NULL");
    }
}
