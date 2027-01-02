using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Sella el botón que se tocó, en la transacción que recibe el mensaje, y después escribe lo que se contesta. Guardar lo confirmado no pasa
/// por acá: el servicio del área abre su propia transacción.
/// </summary>
internal sealed class WhatsAppPersonActionWriter(IWhatsAppChatRepository chats, IWhatsAppAssistantActionRepository actions,
    WhatsAppPersonReplyWriter replies, WhatsAppPersonTextBuilder texts, IMessageQueue queue, TimeProvider clock)
{
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(5);

    /// <summary>False si el botón no es de una propuesta de este chat. Lo que llega del proveedor solo señala la fila: el resto sale de ella.</summary>
    internal async Task<bool> TrySealAsync(Guid organizationId, WhatsAppChat chat, WhatsAppChatMessage tap, string? replyId, DateTime nowUtc, CancellationToken ct)
    {
        if (chat.Inbox != WhatsAppInbox.Internal || !WhatsAppAssistantButtonPayload.TryRead(replyId, out var id, out var position)
            || await actions.FindAsync(chat.Inbox, chat.Id, id, ct) is not { Kind: WhatsAppPersonActionKind.Answer or WhatsAppPersonActionKind.Result } card
            || WhatsAppPersonQuestionWriter.Read(card) is not { ProposalId: not null } details) return false;
        var sealedTap = details with
        {
            Messages = [tap.Id],
            LeavesPending = false,
            NeedsPerson = false,
            Outcome = null,
            Button = position,
            TappedAtUtc = tap.CreatedAtUtc,
        };
        actions.Add(WhatsAppPersonReplyWriter.Decide(chat, tap.Id, WhatsAppPersonReplyWriter.ConfirmPosition, WhatsAppPersonActionKind.Confirm, sealedTap, nowUtc));
        await queue.SendAsync(new SaveWhatsAppAssistantAction(organizationId, chat.Id, tap.Id), ct);
        return true;
    }

    /// <summary>Otra copia, o la app, lo está guardando en este momento: vuelve enseguida a ver cómo terminó.</summary>
    internal async Task<Result> WaitAsync(SaveWhatsAppAssistantAction message, CancellationToken ct)
    {
        await queue.SendAsync(message, Retry, ct);
        return Result.Success();
    }

    /// <summary>Una sola contestación por toque, aunque la cola lo repita o lo atiendan dos copias.</summary>
    internal async Task<Result> SettleAsync(SaveWhatsAppAssistantAction message, WhatsAppPersonActionAnswer answer, CancellationToken ct)
    {
        if (await chats.GetByIdForUpdateAsync(message.ChatId, ct) is not { } chat
            || await actions.GetPersonRowForUpdateAsync(chat.Id, WhatsAppPersonActionKind.Confirm, message.MessageId, ct) is not { ConsolidatedAtUtc: null } tap
            || WhatsAppPersonQuestionWriter.Read(tap) is not { } details) return Result.Success();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        tap.TryConsolidate(nowUtc);
        var result = details with { Outcome = answer.Outcome, ProposalId = answer.Outcome == WhatsAppPersonOutcome.Late ? details.ProposalId : null };
        if (await replies.SendAsync(chat, WhatsAppPersonReplyWriter.Decide(chat, message.MessageId, WhatsAppPersonReplyWriter.ResultPosition,
                WhatsAppPersonActionKind.Result, result, nowUtc), await texts.ActionAsync(chat, answer, details.ConversationId, ct), nowUtc, ct)
            && await replies.AnsweredEverythingAsync(chat, result, ct)) chat.CompletePrivateAnswers();
        return Result.Success();
    }
}
