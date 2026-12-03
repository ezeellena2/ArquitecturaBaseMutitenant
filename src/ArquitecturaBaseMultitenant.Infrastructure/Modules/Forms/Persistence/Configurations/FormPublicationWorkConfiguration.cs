using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>Registro técnico global en <c>platform.FormPublicationWorks</c> para el worker de publicación (E14, §3).</summary>
internal sealed class FormPublicationWorkConfiguration : IEntityTypeConfiguration<FormPublicationWork>
{
    public void Configure(EntityTypeBuilder<FormPublicationWork> builder)
    {
        builder.ToTable("FormPublicationWorks", Schemas.Platform);
        builder.HasKey(work => work.Id);
        builder.Property(work => work.Id).ValueGeneratedNever();
        builder.Ignore(work => work.IsTerminal);
        builder.Property(work => work.Culture).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(work => work.TimeZoneId).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(work => work.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.HasIndex(work => new { work.Status, work.NextCheckAtUtc, work.LeaseExpiresAtUtc, work.Id });
        builder.HasIndex(work => new { work.NextCheckAtUtc, work.Id })
            .HasDatabaseName("IX_FormPublicationWorks_Open")
            .HasFilter($"\"Status\" = '{nameof(FormPublicationWorkStatus.Pending)}' OR \"Status\" = '{nameof(FormPublicationWorkStatus.Running)}'");
        builder.HasIndex(work => new { work.TenantId, work.Id });
    }
}
