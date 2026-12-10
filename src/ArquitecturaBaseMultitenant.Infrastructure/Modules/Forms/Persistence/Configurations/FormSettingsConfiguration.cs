using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormOrganizationSettingsConfiguration : IEntityTypeConfiguration<FormOrganizationSettings>
{
    public void Configure(EntityTypeBuilder<FormOrganizationSettings> builder)
    {
        builder.ToTable("FormOrganizationSettings", Schemas.Tenant, table => table.HasCheckConstraint(
            "CK_FormOrganizationSettings_MaxFileMiB", $"\"MaxFileMiB\" BETWEEN {FormFileLimits.MinFileMiB} AND {FormFileLimits.MaxFileMiB}"));
        builder.HasKey(settings => new { settings.TenantId, settings.Id });
        builder.HasIndex(settings => settings.TenantId).IsUnique();
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(settings => settings.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FormPlatformSettingsConfiguration : IEntityTypeConfiguration<FormPlatformSettings>
{
    public void Configure(EntityTypeBuilder<FormPlatformSettings> builder)
    {
        builder.ToTable("FormPlatformSettings", Schemas.Platform, table =>
        {
            table.HasCheckConstraint("CK_FormPlatformSettings_Singleton", $"\"Id\" = '{FormPlatformSettings.SingletonIdValue}'");
            table.HasCheckConstraint("CK_FormPlatformSettings_MaxFileMiB",
                $"\"MaxFileMiB\" BETWEEN {FormFileLimits.MinFileMiB} AND {FormFileLimits.MaxFileMiB}");
        });
        builder.HasKey(settings => settings.Id);
        builder.Property(settings => settings.Id).ValueGeneratedNever();
    }
}
