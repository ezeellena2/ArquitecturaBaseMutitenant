using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Relee la pregunta anotada y su respuesta con la cuenta del chat, y dice qué corresponde mandar. No escribe.</summary>
internal sealed class WhatsAppPersonQuestionResolver(IWhatsAppAssistantActionRepository actions, ILinkedChannelCapabilityReadOnlyScope accounts)
{
    /// <summary>La que todavía no llegó al Asistente. Puede haber perdido sus referencias por la retención.</summary>
    internal async Task<WhatsAppAssistantAction?> FindWaitingAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
        await actions.FindPersonQuestionAsync(chatId, messageId, ct) is { ConsolidatedAtUtc: null } question ? question : null;

    /// <summary>Sin resultado no sale nada: la persona la detuvo, cortó el permiso o alguien tomó el chat.</summary>
    internal async Task<(WhatsAppPersonOutcome? Outcome, LinkedPersonAnswer? Answer)> ReadAnswerAsync(LinkedPersonTurn receipt, CancellationToken ct)
    {
        var read = await accounts.RunForLinkedAccountAsync<WhatsAppLinkedQuestionRequester, LinkedPersonAnswer>(receipt.AccountId,
            (requester, token) => requester.ReadAsync(receipt, token), ct);
        if (read.IsSuccess)
            return read.Value.State switch
            {
                LinkedPersonAnswerState.Complete => (read.Value.Text is null ? WhatsAppPersonOutcome.InApp : WhatsAppPersonOutcome.Answer, read.Value),
                LinkedPersonAnswerState.Pending => throw Invariant.Broken("The answer was announced before its turn finished."),
                LinkedPersonAnswerState.Stopped => (null, null),
                LinkedPersonAnswerState.Revoked => (WhatsAppPersonOutcome.Revoked, null),
                LinkedPersonAnswerState.Changed => (WhatsAppPersonOutcome.Changed, null),
                _ => (WhatsAppPersonOutcome.Failed, null),
            };

        // El chat sigue permitido, así que lo que cambió es el permiso de algo que se consultó.
        var access = await accounts.RunForLinkedAccountAsync<WhatsAppPersonAccessResolver, WhatsAppPersonAccess>(receipt.AccountId,
            (resolver, token) => resolver.ReadAsync(receipt.Origin.ChatId, receipt.AccountId, token), ct);
        return access is { IsSuccess: true, Value: { Attended: false, Grant: { } grant } } && grant.PeriodId == receipt.Origin.PeriodId
            && grant.PhoneId == receipt.Origin.PhoneId && grant.AllowedAtUtc == receipt.Origin.AllowedAtUtc ? (WhatsAppPersonOutcome.Revoked, null) : (null, null);
    }
}
