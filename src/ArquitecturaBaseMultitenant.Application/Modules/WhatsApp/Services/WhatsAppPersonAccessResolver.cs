using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Corre como la cuenta del chat. Distingue a quien no lo permitió de quien no puede usarlo, y si una persona atiende el chat.</summary>
internal sealed class WhatsAppPersonAccessResolver(IWhatsAppAssistantAccessReader reader, IEnumerable<IEmployeeAssistantConsent> consents,
    IEnumerable<IEmployeeAssistantAccess> assistants, ILegalReader legal, IMemberReader members, TimeProvider clock)
{
    internal async Task<Result<WhatsAppPersonAccess>> ReadAsync(Guid chatId, Guid userId, CancellationToken ct)
    {
        if (consents.SingleOrDefault() is not { } consent || assistants.SingleOrDefault() is not { } assistant
            || !await consent.IsOfferedAsync(userId, ct)) return new WhatsAppPersonAccess(false, null, false);
        var row = await reader.FindAsync(chatId, ct);
        var grant = row is not null && row.Grant.UserId == userId && await assistant.CanUseAsync(userId, ct) ? row.Grant : null;
        var access = new WhatsAppPersonAccess(true, grant, row?.TakenOrRequested ?? false);
        if (grant is not null) return access;
        var terms = await legal.ListPendingAsync(userId, clock.GetUtcNow().UtcDateTime, ct);
        var period = (await members.FindByUserIdAsync(userId, ct))?.PeriodId;
        return access with
        {
            PendingTerms = terms.Count != 0,
            Notice = new(period, terms.Count == 0 ? consent.NoticeVersion : string.Join(',', terms.Select(document => document.Id.ToString("N")).Order())),
        };
    }
}
