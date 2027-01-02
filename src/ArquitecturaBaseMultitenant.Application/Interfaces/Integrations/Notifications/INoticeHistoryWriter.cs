using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;

/// <summary>Agrega una novedad en la transacción que produce el hecho. No envía, no confirma y no abre otra transacción.</summary>
public interface INoticeHistoryWriter
{
    /// <summary>El productor elige al destinatario autorizado. True solo si se incorpora una fila nueva.</summary>
    Task<bool> AddAsync(NoticeHistoryItem item, CancellationToken ct);
}
