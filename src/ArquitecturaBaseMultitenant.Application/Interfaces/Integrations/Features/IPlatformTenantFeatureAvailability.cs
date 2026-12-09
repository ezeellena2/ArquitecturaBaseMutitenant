namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;

/// <summary>Consulta la habilitación efectiva de una organización ya resuelta por Plataforma o un trabajo de fondo.</summary>
public interface IPlatformTenantFeatureAvailability
{
    Task<bool> IsBusinessModuleEnabledAsync(Guid tenantId, string key, CancellationToken cancellationToken);
}
