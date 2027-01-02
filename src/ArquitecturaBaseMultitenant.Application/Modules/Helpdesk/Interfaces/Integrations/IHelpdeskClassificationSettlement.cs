namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Pasada diaria que reemplaza cada reserva de clasificación por el costo real y libera las que vencieron sin uso.</summary>
public interface IHelpdeskClassificationSettlement
{
    /// <summary>Devuelve cuántas operaciones fallaron. Un costo que todavía no está disponible queda para la próxima pasada.</summary>
    Task<int> RunAsync(CancellationToken ct);
}
