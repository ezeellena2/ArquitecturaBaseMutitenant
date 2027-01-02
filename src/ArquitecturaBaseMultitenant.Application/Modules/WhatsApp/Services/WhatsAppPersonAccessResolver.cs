using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Corre como la cuenta del chat. Distingue a quien no lo permitió de quien no puede usarlo, y si una persona atiende el chat.</summary>
internal sealed class WhatsAppPersonAccessResolver(IWhatsAppAssistantAccessReader reader, IEnumerable<IEmployeeAssistantConsent> consents,
    IEnumerable<IEmployeeAssistantAccess> assistants)
{
    internal async Task<Result<WhatsAppPersonAccess>> ReadAsync(Guid chatId, Guid userId, CancellationToken ct)
    {
        if (consents.SingleOrDefault() is not { } consent || assistants.SingleOrDefault() is not { } assistant
            || !await consent.IsOfferedAsync(userId, ct)) return new WhatsAppPersonAccess(false, null, false);
        var row = await reader.FindAsync(chatId, ct);
        var grant = row is not null && row.Grant.UserId == userId && await assistant.CanUseAsync(userId, ct) ? row.Grant : null;
        return new WhatsAppPersonAccess(true, grant, row?.TakenOrRequested ?? false)
        {
            PendingTerms = grant is null && (await consent.CheckAsync(userId, consent.NoticeVersion, ct)).Error == LegalErrors.AcceptanceRequired,
        };
    }
}
