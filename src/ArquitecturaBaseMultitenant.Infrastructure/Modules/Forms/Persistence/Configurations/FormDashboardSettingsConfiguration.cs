using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// Los ajustes personales del tablero de respuestas de un formulario (E15, §Datos): privados de la organización con RLS, sin
/// <c>IVersioned</c> ni auditoría porque son de una sola persona, y sin FK en <c>UserId</c> porque la cuenta es global.
/// </summary>
internal sealed class FormDashboardSettingsConfiguration : IEntityTypeConfiguration<FormDashboardSettings>
{
    public void Configure(EntityTypeBuilder<FormDashboardSettings> builder)
    {
        builder.ToTable("FormDashboardSettings", Schemas.Tenant);
        builder.HasKey(settings => new { settings.TenantId, settings.UserId, settings.DefinitionId });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(settings => settings.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(settings => new { settings.TenantId, settings.DefinitionId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(settings => settings.Settings).HasColumnType("jsonb").IsRequired();
        builder.Property(settings => settings.UpdatedAtUtc).IsRequired();
    }
}
