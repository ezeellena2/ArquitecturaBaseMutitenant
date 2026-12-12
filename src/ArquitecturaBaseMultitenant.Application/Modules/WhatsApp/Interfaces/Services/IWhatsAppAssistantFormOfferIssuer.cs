using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Valida la oferta vigente y encola dentro de la transacción del turno, con el chat previamente bloqueado.</summary>
/// <remarks>Un resultado fallido termina antes de preparar la salida. Una falla técnica después de preparar una escritura se propaga para revertir toda la transacción.</remarks>
internal interface IWhatsAppAssistantFormOfferIssuer
{
    Task<Result<WhatsAppAssistantFormOfferReceipt>> IssueAsync(WhatsAppChat lockedChat, Guid definitionId, Guid versionId,
        IReadOnlyList<StructuredCapturedValue> prefill, Guid? agentId, CancellationToken ct);

    Task<Result<WhatsAppAssistantFormOfferReceipt>> IssueAsync(WhatsAppChat lockedChat, Guid definitionId, Guid versionId,
        IReadOnlyList<StructuredCapturedValue> prefill, CancellationToken ct) =>
        IssueAsync(lockedChat, definitionId, versionId, prefill, agentId: null, ct);
}

internal sealed record WhatsAppAssistantFormOfferReceipt(Guid SessionId, Guid MessageId, Guid OutboxMessageId);
