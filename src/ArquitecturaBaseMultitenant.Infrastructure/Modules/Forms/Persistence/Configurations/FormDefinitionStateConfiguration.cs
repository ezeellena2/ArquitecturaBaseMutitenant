using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// La fila de estado operativo de un formulario (E14, §3 y T7): versión activa, bloqueo del prefijo, numeración correlativa y la baja
/// (E17), sin <c>IVersioned</c> ni auditoría para no invalidar la edición del borrador. La baja la audita el servicio con <c>IAuditLog</c>.
/// </summary>
internal sealed class FormDefinitionStateConfiguration : IEntityTypeConfiguration<FormDefinitionState>
{
    public void Configure(EntityTypeBuilder<FormDefinitionState> builder)
    {
        builder.ToTable("FormDefinitionStates", Schemas.Tenant);
        builder.HasKey(state => new { state.TenantId, state.DefinitionId });
        builder.Ignore(state => state.IsPrefixLocked);
        builder.Ignore(state => state.IsDeactivated);
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(state => state.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(state => new { state.TenantId, state.DefinitionId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<FormRuleSet>().WithMany()
            .HasForeignKey(state => new { state.TenantId, state.DefinitionId, state.ActiveRuleSetId })
            .HasPrincipalKey(rules => new { rules.TenantId, rules.DefinitionId, rules.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormSuggestionSet>().WithMany()
            .HasForeignKey(state => new { state.TenantId, state.DefinitionId, state.ActiveSuggestionSetId })
            .HasPrincipalKey(suggestions => new { suggestions.TenantId, suggestions.DefinitionId, suggestions.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormPdfDesignRevision>().WithMany()
            .HasForeignKey(state => new { state.TenantId, state.DefinitionId, state.ActivePdfDesignId })
            .HasPrincipalKey(design => new { design.TenantId, design.DefinitionId, design.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormVersion>().WithMany()
            .HasForeignKey(state => new { state.TenantId, state.DefinitionId, state.ActiveVersionId })
            .HasPrincipalKey(version => new { version.TenantId, version.DefinitionId, version.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
