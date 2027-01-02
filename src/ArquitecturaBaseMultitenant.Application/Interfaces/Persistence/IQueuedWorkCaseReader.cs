using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Los pedidos trabados de una organización, también los que viajan sin ella y son suyos, o los que son solo de Plataforma.</summary>
public interface IQueuedWorkCaseReader
{
    /// <summary>Las funciones instaladas que pueden tener casos en ese ámbito.</summary>
    IReadOnlyList<WorkFunctionRow> Functions(bool platform);

    /// <summary>Del más nuevo al más viejo, hasta <c>Window.Limit</c>. Con un identificador, solo ese.</summary>
    Task<IReadOnlyList<QueuedWorkCaseRow>> ListAsync(Guid? tenantId, IReadOnlyCollection<string> functionKeys, Guid? id, StuckWorkWindow window,
        CancellationToken ct);
}
