using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhatsAppUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Mapeo EF de <see cref="WhatsAppFlowBinding"/> en <c>tenant."WhatsAppFlowBindings"</c> con RLS de organización (E14, §3 y B6).</summary>
internal sealed class WhatsAppFlowBindingConfiguration : IEntityTypeConfiguration<WhatsAppFlowBinding>
{
    internal const string DeprecationDueIndex = "IX_WhatsAppFlowBindings_DeprecationDue";

    public void Configure(EntityTypeBuilder<WhatsAppFlowBinding> builder)
    {
        builder.ToTable("WhatsAppFlowBindings", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });

        builder.HasOne<ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(row => row.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(row => row.WabaId).HasMaxLength(WhatsAppTextLimits.MetaIdentifier).IsRequired();
        builder.Property(row => row.MetaFlowId).HasMaxLength(WhatsAppTextLimits.MetaIdentifier);
        builder.Property(row => row.FlowName).HasMaxLength(WhatsAppFlowLimits.FlowName).IsRequired();
        builder.Property(row => row.Step).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.Profile).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.FlowJsonHash).HasMaxLength(WhatsAppFlowLimits.ContentHashLength).IsRequired();
        builder.Property(row => row.FieldMap).HasColumnType("jsonb").IsRequired();
        builder.Property(row => row.ErrorCode).HasMaxLength(WhatsAppFlowLimits.ErrorCode);
        builder.Property(row => row.DeprecationState).HasConversion<string>().HasMaxLength(TextLimits.ShortName);

        builder.HasIndex(row => new { row.TenantId, row.VersionId, row.WabaId })
            .IsUnique()
            .HasDatabaseName(WhatsAppUniqueKeys.FlowBindingVersionWaba);

        builder.HasIndex(row => row.MetaFlowId)
            .IsUnique()
            .HasFilter("\"MetaFlowId\" IS NOT NULL")
            .HasDatabaseName(WhatsAppUniqueKeys.FlowBindingMetaFlowId);

        builder.HasIndex(row => new { row.TenantId, row.PublicationId });

        // El worker de deprecación (E17) recorre por organización solo lo publicado y sin deprecar, por su próxima revisión. Lo crea
        // con CONCURRENTLY la migración FormLifecycleDeprecationIndex. Su condición es leakproof (igualdad de texto e IS NULL), así
        // entra como mt_app bajo la RLS forzada; quien lo lea repite las dos condiciones en su consulta.
        builder.HasIndex(row => new { row.TenantId, row.DeprecationNextCheckAtUtc })
            .HasFilter("\"State\" = 'Published' AND \"DeprecatedAtUtc\" IS NULL")
            .HasDatabaseName(DeprecationDueIndex);
    }
}
