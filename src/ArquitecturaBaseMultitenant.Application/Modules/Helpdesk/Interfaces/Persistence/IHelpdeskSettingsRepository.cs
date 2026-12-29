using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Toma la fila de la instalación y comprueba la versión, también al crear por primera vez.</summary>
public interface IHelpdeskSettingsRepository
{
    Task<HelpdeskSettings?> GetForUpdateAsync(uint expectedVersion, CancellationToken ct);
    void Add(HelpdeskSettings row);
    void MarkUpdated(HelpdeskSettings row);
}
