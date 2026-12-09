using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Configurations;

internal sealed class IntegrationCredentialSecretConfiguration : IEntityTypeConfiguration<IntegrationCredentialSecret>
{
    public void Configure(EntityTypeBuilder<IntegrationCredentialSecret> builder)
    {
        builder.ToTable("IntegrationCredentialSecrets", Schemas.Identity, table =>
            table.HasCheckConstraint("CK_IntegrationCredentialSecrets_HashLength", "octet_length(\"Hash\") = 32"));
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Prefix).HasMaxLength(IntegrationCredentialSecret.PrefixLength)
            .UseCollation("C");
        builder.HasIndex(row => row.Prefix).IsUnique()
            .HasDatabaseName(UniqueKeys.IntegrationCredentialPrefix);
        builder.HasOne<IntegrationCredential>().WithOne()
            .HasForeignKey<IntegrationCredentialSecret>(row => new { row.TenantId, row.CredentialId })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
