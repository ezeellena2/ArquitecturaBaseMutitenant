using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormOrganizationSettingsConfiguration : IEntityTypeConfiguration<FormOrganizationSettings>
{
    public void Configure(EntityTypeBuilder<FormOrganizationSettings> builder)
    {
        builder.ToTable("FormOrganizationSettings", Schemas.Tenant, table =>
        {
            table.HasCheckConstraint("CK_FormOrganizationSettings_MaxFileMiB",
                $"\"MaxFileMiB\" BETWEEN {FormFileLimits.MinFileMiB} AND {FormFileLimits.MaxFileMiB}");
            table.HasCheckConstraint("CK_FormOrganizationSettings_DocumentLimits",
                "\"LoadsPerSpreadsheet\" BETWEEN 1 AND 10 AND \"PdfPages\" BETWEEN 1 AND 10 AND \"RereadsPerPersonPerDay\" BETWEEN 1 AND 100 AND \"SimilarDocumentsToSuggest\" BETWEEN 2 AND 20 AND \"ProposedExpiryDays\" BETWEEN 1 AND 3650 AND \"DiscardedRetentionDays\" BETWEEN 1 AND 3650");
        });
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
            table.HasCheckConstraint("CK_FormPlatformSettings_DocumentLimits",
                "\"MaxLoadsPerSpreadsheet\" BETWEEN 1 AND 10 AND \"MaxPdfPages\" BETWEEN 1 AND 10 AND \"MaxRereadsPerPersonPerDay\" BETWEEN 1 AND 100 AND \"MaxSimilarDocumentsToSuggest\" BETWEEN 2 AND 20 AND \"MaxProposedExpiryDays\" BETWEEN 1 AND 3650 AND \"MaxDiscardedRetentionDays\" BETWEEN 1 AND 3650");
        });
        builder.HasKey(settings => settings.Id);
        builder.Property(settings => settings.Id).ValueGeneratedNever();
    }
}
