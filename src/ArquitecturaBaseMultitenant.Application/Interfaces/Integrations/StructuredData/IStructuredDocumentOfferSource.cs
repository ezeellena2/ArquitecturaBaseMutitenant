using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>Revalida la propuesta dentro de la unidad de trabajo del canal, con la conversación ya bloqueada.</summary>
public interface IStructuredDocumentOfferSource
{
    Task<StructuredDocumentOffer?> LockDocumentOfferAsync(StructuredDocumentOfferReference source, Guid channelId,
        Guid conversationId, CancellationToken ct);

    Task<StructuredDocumentAttachment?> LockDocumentResendAttachmentAsync(StructuredDocumentResendSource source, CancellationToken ct);
}
