using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Configurations;

internal sealed class IntegrationCredentialConfiguration : IEntityTypeConfiguration<IntegrationCredential>
{
    public void Configure(EntityTypeBuilder<IntegrationCredential> builder)
    {
        builder.ToTable("IntegrationCredentials", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(row => row.Name).HasMaxLength(IntegrationCredential.NameMaxLength);
        builder.Property(row => row.NormalizedName).HasMaxLength(IntegrationCredential.NameMaxLength);
        builder.Property(row => row.Description).HasMaxLength(TextLimits.Description);
        builder.Property(row => row.Prefix).HasMaxLength(IntegrationCredentialSecret.PrefixLength);
        builder.Property(row => row.Last4).HasMaxLength(IntegrationCredentialSecret.Last4Length);
        builder.Property(row => row.CreatorKind).HasConversion<string>().HasMaxLength(TextLimits.ShortCode);
        builder.HasIndex(row => new { row.TenantId, row.Name, row.Id });
        builder.HasIndex(row => new { row.TenantId, row.NormalizedName, row.ExpiresAtUtc })
            .HasFilter("\"RevokedAtUtc\" IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.ExpiresAtUtc, row.Id })
            .HasFilter("\"RevokedAtUtc\" IS NULL");
    }
}
