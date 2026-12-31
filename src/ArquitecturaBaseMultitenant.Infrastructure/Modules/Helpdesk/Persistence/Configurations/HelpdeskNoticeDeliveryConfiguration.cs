using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>La baja de la participación o del hecho retira la posibilidad de usar el envío.</summary>
internal sealed class HelpdeskNoticeDeliveryConfiguration : IEntityTypeConfiguration<HelpdeskNoticeDelivery>
{
    public void Configure(EntityTypeBuilder<HelpdeskNoticeDelivery> builder)
    {
        builder.ToTable("HelpdeskNoticeDeliveries", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.UserId, row.PeriodId, row.FactId });
        builder.HasIndex(row => new { row.TenantId, row.MessageId });
        builder.HasOne<HelpdeskParticipant>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.RequestId, row.UserId, row.PeriodId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HelpdeskFact>().WithMany().HasForeignKey(row => new { row.TenantId, row.FactId })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
