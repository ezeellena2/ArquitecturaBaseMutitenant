namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Encola el turno una sola vez para la organización actual dentro de la transacción que deja trabajo.</summary>
public interface IHelpdeskTurnWriter
{
    Task SendAsync(CancellationToken ct);
}
