using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Presupuesto global de clasificación en la misma fila y versión que los demás ajustes de Soporte.</summary>
public interface IHelpdeskClassificationSettingsRepository
{
    /// <summary>Devuelve null si falta la moneda de Plataforma. Si cambió la versión debe informar conflicto.</summary>
    Task<HelpdeskClassificationSettingsRow?> ReadAsync(uint expectedVersion, CancellationToken ct);

    /// <summary>Aplica ambos topes a la fila bloqueada de la transacción actual, sin guardar por separado.</summary>
    void Set(HelpdeskSettings locked, HelpdeskClassificationSettingsRow settings);
}
