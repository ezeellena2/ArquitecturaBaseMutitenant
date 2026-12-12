using ArquitecturaBaseMultitenant.Application.Common.Quotas;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed record WhatsAppAssistantReservation(WindowQuotaKey Key, int Amount);

internal sealed record WhatsAppAssistantAdmission(IReadOnlyDictionary<WhatsAppConversationCharge, WhatsAppAssistantReservation> Reservations,
    WhatsAppNeedsPersonReason? LimitReached, int? RejectedLimit = null);

/// <summary>Reserva el costo completo del plan dentro de la transacción que escribe los mensajes de salida.</summary>
internal sealed class WhatsAppAssistantCounterGuard(ITenantContext tenant, IPrivacyKeyHasher hashes,
    WindowQuotaWindowResolver windows, IWindowQuotaCounter counter)
{
    internal async Task<WhatsAppAssistantAdmission> TryReserveAsync(Guid chatId, string timeZoneId,
        IReadOnlyList<WhatsAppPlannedAction> actions, ConversationAgentInboxLimits limits, CancellationToken ct)
    {
        var charges = actions.Where(action => action.Charge != WhatsAppConversationCharge.None).ToArray();
        var reservations = new Dictionary<WhatsAppConversationCharge, WhatsAppAssistantReservation>();
        if (charges.Length == 0) return new(reservations, null);

        var window = windows.CurrentCivilDay(timeZoneId);
        var subject = hashes.ForWindowQuotaSubject(tenant.RequiredTenantId, WindowQuotaSubjectKind.Chat, chatId);
        foreach (var group in charges.GroupBy(action => action.Charge).OrderBy(group => group.Key))
        {
            var (purpose, limit, rejection) = group.Key == WhatsAppConversationCharge.Reply
                ? (WindowQuotaPurpose.AssistantReply, limits.RepliesPerDay, WhatsAppNeedsPersonReason.DailyReplyLimit)
                : (WindowQuotaPurpose.AssistantFormOffer, limits.FormOffersPerDay, WhatsAppNeedsPersonReason.DailyOfferLimit);
            var key = new WindowQuotaKey(purpose, window.Key, subject);
            var amount = group.Count();
            var tally = await counter.TryReserveAsync([new(key, window.EndUtc, limit)], amount, ct);
            if (!tally.Admitted)
            {
                // Estos cubos siguen bloqueados por la UoW. Ningún otro turno observa una admisión parcial.
                foreach (var reservation in reservations.Values) await ReleaseAsync(reservation, ct);
                reservations.Clear();
                return new(reservations, rejection, limit);
            }
            reservations.Add(group.Key, new(key, amount));
        }
        return new(reservations, null);
    }

    internal Task ReleaseAsync(WhatsAppAssistantReservation reservation, CancellationToken ct) =>
        counter.ReleaseAsync([reservation.Key], reservation.Amount, ct);
}
