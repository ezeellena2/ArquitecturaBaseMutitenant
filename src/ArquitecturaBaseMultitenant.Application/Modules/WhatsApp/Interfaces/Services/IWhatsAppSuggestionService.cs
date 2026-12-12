using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IWhatsAppSuggestionService
{
    Task<Result<SendWhatsAppFormResponse>> SendAsync(WhatsAppInbox inbox, Guid chatId, Guid suggestionId,
        IReadOnlyList<Guid>? fieldIds, CancellationToken ct);
    Task<Result> DismissAsync(WhatsAppInbox inbox, Guid chatId, Guid suggestionId, CancellationToken ct);
}
