namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;

/// <summary>
/// Puerto neutral disparado dentro de la unidad de trabajo de <c>PlatformFeatureWriter</c> cuando Plataforma habilita un módulo
/// en <c>TenantFeatures</c> (enmienda 2026-12-08 a ADR 0076, KAN-427 y KAN-472), para que cada módulo despierte en el outbox
/// transaccional de PostgreSQL sus publicaciones o envíos pendientes sin depender de un rescate por minuto.
/// </summary>
public interface IModuleActivationObserver
{
    Task OnModuleActivatedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken);
}
