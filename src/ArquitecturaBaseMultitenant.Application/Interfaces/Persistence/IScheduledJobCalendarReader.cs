using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>El catálogo instalado limita tanto la lectura del calendario como la del historial.</summary>
public interface IScheduledJobCalendarReader
{
    IReadOnlyCollection<ScheduledJobDefinitionRow> Installed { get; }
    Task<IReadOnlyList<ScheduledJobCalendarRow>> ListAsync(string[] ids, CancellationToken ct);
}
