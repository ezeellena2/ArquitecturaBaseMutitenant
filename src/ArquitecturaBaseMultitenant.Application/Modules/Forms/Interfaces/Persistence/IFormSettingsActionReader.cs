using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Valores de la organización que se comparan al revisar un cambio, sin exponer los topes de Plataforma.</summary>
public interface IFormSettingsActionReader
{
    Task<FormOrganizationSettingsRow> ReadOrganizationAsync(CancellationToken ct);
}

/// <summary>Tope vigente para calcular el valor inicial cuando aún no existe una configuración elegida.</summary>
public interface IFormFileLimitPolicy
{
    Task<ModuleLimitCeiling> OrganizationCeilingAsync(CancellationToken ct);
}
