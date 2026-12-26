using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>Lo que se usó del Asistente en un mes, por organización o por persona, y lo que cada una lleva usado hoy.</summary>
public interface IAssistantUsageReader
{
    Task<AssistantUsageReadPage> ListOrganizationAsync(DateOnly month, AssistantUsageGrouping grouping,
        int page, int pageSize, DateTime nowUtc, CancellationToken cancellationToken);
    Task<AssistantUsageReadPage> ListPlatformAsync(DateOnly month, int page, int pageSize,
        CancellationToken cancellationToken);
    /// <summary>Las filas del cupo de varias personas de la organización, con el mismo criterio que la admisión de cada una.</summary>
    Task<IReadOnlyList<AssistantPersonDailyUsageRow>> ListDailyAsync(IReadOnlyCollection<Guid> userIds,
        AssistantMode mode, DateOnly day, DateTime nowUtc, CancellationToken cancellationToken);
}
