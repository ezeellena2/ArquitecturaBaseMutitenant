using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class DisabledWhatsAppAssistantFormOfferIssuer : IWhatsAppAssistantFormOfferIssuer
{
    public Task<Result<WhatsAppAssistantFormOfferReceipt>> IssueAsync(WhatsAppChat lockedChat, Guid definitionId, Guid versionId,
        IReadOnlyList<StructuredCapturedValue> prefill, Guid? agentId, CancellationToken ct) =>
        Task.FromResult<Result<WhatsAppAssistantFormOfferReceipt>>(WhatsAppErrors.FlowNotPublishedForNumber);
}
