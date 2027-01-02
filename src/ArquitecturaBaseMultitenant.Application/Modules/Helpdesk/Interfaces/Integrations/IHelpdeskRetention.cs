using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Limpieza diaria repartida por organización, incluso con la conexión de Soporte deshabilitada.</summary>
public interface IHelpdeskRetention
{
    Task<ScheduledJobResult> RunAsync(bool reconciled, CancellationToken ct);
}
