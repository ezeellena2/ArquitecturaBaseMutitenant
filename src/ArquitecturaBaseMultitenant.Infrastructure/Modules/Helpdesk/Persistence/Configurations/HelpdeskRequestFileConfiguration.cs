using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>Un lugar por captura, con claves compuestas para que el archivo pertenezca a la misma organización.</summary>
internal sealed class HelpdeskRequestFileConfiguration : IEntityTypeConfiguration<HelpdeskRequestFile>
{
    public void Configure(EntityTypeBuilder<HelpdeskRequestFile> builder)
    {
        builder.ToTable("HelpdeskRequestFiles", Schemas.Tenant, table =>
            table.HasCheckConstraint("CK_HelpdeskRequestFiles_Position", "\"Position\" >= 0"));
        builder.HasKey(item => new { item.TenantId, item.RequestId, item.Position });
        builder.HasOne<HelpdeskRequest>().WithMany().HasForeignKey(item => new { item.TenantId, item.RequestId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(item => new { item.TenantId, item.FileId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.TenantId, item.FileId, item.RequestId }).IsUnique();
    }
}
