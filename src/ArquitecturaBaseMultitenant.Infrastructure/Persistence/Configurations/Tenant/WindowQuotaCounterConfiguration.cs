using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

internal sealed class WindowQuotaCounterConfiguration : IEntityTypeConfiguration<WindowQuotaCounter>
{
    public void Configure(EntityTypeBuilder<WindowQuotaCounter> builder)
    {
        builder.ToTable("WindowQuotaCounters", Schemas.Tenant, table =>
            table.HasCheckConstraint("CK_WindowQuotaCounters_Count", "\"Count\" >= 0"));
        builder.HasKey(row => new { row.TenantId, row.Purpose, row.WindowKey, row.SubjectHash });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.WindowKey).HasMaxLength(WindowQuotaKey.WindowKeyMaxLength);
        builder.Property(row => row.SubjectHash).HasMaxLength(WindowQuotaKey.SubjectHashLength);
        builder.HasIndex(row => new { row.ExpiresAtUtc, row.TenantId });
        builder.HasIndex(row => new { row.TenantId, row.ExpiresAtUtc });
    }
}
