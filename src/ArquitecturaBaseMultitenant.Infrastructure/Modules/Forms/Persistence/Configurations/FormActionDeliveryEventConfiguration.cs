using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormActionDeliveryEventConfiguration : IEntityTypeConfiguration<FormActionDeliveryEvent>
{
    public void Configure(EntityTypeBuilder<FormActionDeliveryEvent> builder)
    {
        // La migración FormActionDeliveryEvents agrega la RLS y protege el historial de ediciones y borrados.
        builder.ToTable("FormActionDeliveryEvents", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<FormRecord>().WithMany().HasForeignKey(row => new { row.TenantId, row.RecordId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormActionExecution>().WithMany().HasForeignKey(row => new { row.TenantId, row.ExecutionId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(row => new { row.TenantId, row.RecordId, row.AtUtc, row.Id });
    }
}
