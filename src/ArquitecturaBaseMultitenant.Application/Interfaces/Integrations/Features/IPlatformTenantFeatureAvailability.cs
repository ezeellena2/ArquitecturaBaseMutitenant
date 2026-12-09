namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;

/// <summary>Consulta la habilitación efectiva de una organización que Plataforma ya autorizó a administrar.</summary>
public interface IPlatformTenantFeatureAvailability
{
    Task<bool> IsBusinessModuleEnabledAsync(Guid tenantId, string key, CancellationToken cancellationToken);
}
