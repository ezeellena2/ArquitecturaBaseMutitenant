using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Contrasta una instalación completa antes de admitir la limpieza de los cierres vinculados.</summary>
public interface IHelpdeskReconcileService
{
    Task<Result<int>> RunAsync(CancellationToken ct);
}
