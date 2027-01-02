using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Pasada diaria que reemplaza cada reserva de clasificación por el costo real y libera las que vencieron sin uso.</summary>
public interface IHelpdeskClassificationSettlement
{
    /// <summary>Tiene un tiempo máximo. Lo que no entra o todavía no tiene costo queda para la próxima pasada, y lo informa.</summary>
    Task<HelpdeskClassificationSettlementResult> RunAsync(CancellationToken ct);
}
