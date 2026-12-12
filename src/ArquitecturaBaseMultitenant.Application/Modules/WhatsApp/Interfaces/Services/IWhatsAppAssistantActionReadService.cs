using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IWhatsAppAssistantActionReadService
{
    Task<Result<WhatsAppAssistantActionResponse>> GetAsync(WhatsAppInbox inbox, Guid chatId, Guid actionId, CancellationToken ct);
}
