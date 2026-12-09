using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Configurations;

internal sealed class IntegrationCredentialRoleConfiguration : IEntityTypeConfiguration<IntegrationCredentialRole>
{
    public void Configure(EntityTypeBuilder<IntegrationCredentialRole> builder)
    {
        builder.ToTable("IntegrationCredentialRoles", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<IntegrationCredential>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.CredentialId }).OnDelete(DeleteBehavior.Cascade);
        // Borrar una definición quita sus asignaciones a integraciones. El historial queda en la auditoría.
        builder.HasOne<Role>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.RoleId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Company>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.CompanyId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.TenantId, row.CredentialId, row.RoleId, row.CompanyId })
            .IsUnique().AreNullsDistinct(false);
    }
}
