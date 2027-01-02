using ArquitecturaBaseMultitenant.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>La cuenta técnica solo admite la conexión general de Plataforma.</summary>
internal sealed class PlatformOpenRouterCredentialConfiguration : IEntityTypeConfiguration<PlatformOpenRouterCredential>
{
    public void Configure(EntityTypeBuilder<PlatformOpenRouterCredential> builder)
    {
        builder.ToTable("OpenRouterConnections", Schemas.Platform, table =>
            table.HasCheckConstraint("CK_OpenRouterConnections_Singleton", $"\"Id\" = '{PlatformOpenRouterConnection.SingletonId}'"));
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.ProtectedKey).IsRequired();
    }
}
