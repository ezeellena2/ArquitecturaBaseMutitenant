using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Lee los topes de la instalación sin seguimiento ni estado por réplica.</summary>
public interface IHelpdeskSettingsReader
{
    Task<HelpdeskSettingsResponse?> FindAsync(CancellationToken ct);

    /// <summary>De la copia que contesta. No se guarda con los topes.</summary>
    VideoToolStatus VideoTools { get; }
}
