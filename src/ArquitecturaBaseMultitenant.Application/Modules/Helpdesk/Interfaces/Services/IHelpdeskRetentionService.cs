using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Limpieza diaria en los ámbitos con pedidos vencidos, incluso con la conexión de Soporte deshabilitada.</summary>
public interface IHelpdeskRetentionService
{
    Task<Result> RunAsync(bool reconciled, CancellationToken ct);
}
