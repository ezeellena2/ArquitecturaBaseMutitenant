using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IWhatsAppChatUploadService
{
    Task<Result<IdempotentReplayResponse<WhatsAppChatAttachmentAcceptedResponse>>> SendAsync(WhatsAppInbox? inbox, Guid id,
        SendWhatsAppAttachmentRequest request, CancellationToken ct);
}
