using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormRecordFileConfiguration : IEntityTypeConfiguration<FormRecordFile>
{
    public void Configure(EntityTypeBuilder<FormRecordFile> builder)
    {
        builder.ToTable("FormRecordFiles", Schemas.Tenant, table =>
            table.HasCheckConstraint("CK_FormRecordFiles_Position", "\"Position\" >= 0"));
        builder.HasKey(file => new { file.TenantId, file.RecordId, file.FieldId, file.Position });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(file => file.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormRecord>().WithMany().HasForeignKey(file => new { file.TenantId, file.RecordId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(file => new { file.TenantId, file.FileId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(file => new { file.TenantId, file.FileId, file.RecordId });
    }
}
