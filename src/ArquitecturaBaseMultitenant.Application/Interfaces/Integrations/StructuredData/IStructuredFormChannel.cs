using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>
/// Puerto neutral por el que el diseño de definiciones estructuradas comprueba límites, publica versiones, resuelve estados inciertos
/// y pide la vista previa interactiva de un canal externo, sin conocer ese canal.
/// </summary>
public interface IStructuredFormChannel
{
    bool IsAvailable { get; }

    Task<bool> HasConnectedNumberAsync(CancellationToken ct);

    Task<bool> HasAccountWithoutFlowAsync(Guid versionId, CancellationToken ct);

    StructuredFormCheck Check(StructuredFormVersion version);

    Task<StructuredPublicationResult> PublishAsync(StructuredPublicationRequest request, CancellationToken ct);

    Task<StructuredPublicationResult> GetPublicationAsync(Guid publicationId, CancellationToken ct);

    Task<Result> ResolvePublicationAsync(Guid publicationId, bool published, CancellationToken ct);

    /// <summary>Cierra solo vínculos pendientes en la transacción del descarte o fallo, sin llamar al proveedor.</summary>
    Task StageDiscardAsync(Guid publicationId, CancellationToken ct);

    Task<Result<StructuredPreview>> GetPreviewAsync(StructuredPreviewRequest request, CancellationToken ct);

    /// <summary>
    /// Los envíos abiertos y el retiro de cada versión pedida que tiene un Flow en el canal (E17). Se lee fuera de toda transacción.
    /// </summary>
    Task<IReadOnlyList<StructuredRetirementState>> GetRetirementAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct);

    /// <summary>
    /// Pide dentro de la transacción activa que el canal mire qué versiones de esa definición ya no se usan, para retirarlas (KAN-440).
    /// </summary>
    Task ScheduleRetirementCheckAsync(Guid definitionId, CancellationToken ct) => Task.CompletedTask;
}
