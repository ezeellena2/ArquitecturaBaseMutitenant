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

    Task<Result<StructuredPreview>> GetPreviewAsync(StructuredPreviewRequest request, CancellationToken ct);
}
