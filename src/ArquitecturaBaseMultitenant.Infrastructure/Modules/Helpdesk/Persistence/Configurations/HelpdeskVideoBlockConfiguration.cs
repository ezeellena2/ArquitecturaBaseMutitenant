using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>Una parte por índice y permiso. La limpieza del permiso retira su manifiesto en cascada.</summary>
internal sealed class HelpdeskVideoBlockConfiguration : IEntityTypeConfiguration<HelpdeskVideoBlock>
{
    public void Configure(EntityTypeBuilder<HelpdeskVideoBlock> builder)
    {
        builder.ToTable("HelpdeskVideoBlocks", Schemas.Tenant, table =>
            table.HasCheckConstraint("CK_HelpdeskVideoBlocks_Part", """("Index" >= 0 AND "Length" > 0)"""));
        builder.HasKey(item => new { item.TenantId, item.GrantId, item.Index });
        builder.HasOne<HelpdeskVideoGrant>().WithMany().HasForeignKey(item => new { item.TenantId, item.GrantId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.BlockKey).HasMaxLength(TextLimits.StorageKey).IsRequired();
    }
}
