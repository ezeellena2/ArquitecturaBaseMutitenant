using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Una sola cuenta de Plataforma, sin referencias a módulos opcionales ni a organizaciones.</summary>
internal sealed class PlatformJiraConnectionConfiguration : IEntityTypeConfiguration<PlatformJiraConnection>
{
    public void Configure(EntityTypeBuilder<PlatformJiraConnection> builder)
    {
        builder.ToTable("JiraConnections", Schemas.Platform, table =>
            table.HasCheckConstraint("CK_JiraConnections_Singleton", $"\"Id\" = '{PlatformJiraConnection.SingletonIdValue}'"));
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.Site).HasMaxLength(PlatformJiraConnection.MaxSiteLength);
        builder.Property(row => row.AccountEmail).HasMaxLength(Email.MaxLength);
        builder.Property(row => row.ProtectedKey).IsRequired();
    }
}
