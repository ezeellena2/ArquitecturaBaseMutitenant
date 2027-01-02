using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Pasa el chat a una persona cuando la pidió en los mismos mensajes que una consulta. Va después de la respuesta, porque con el chat pedido el
/// Asistente de quien escribió ya no puede contestar. Si la respuesta no sale, el pase va igual.
/// </summary>
internal sealed class WhatsAppPersonHandoffWriter(IWhatsAppAssistantActionRepository actions, IWhatsAppAssistantTurnReader history,
    IWhatsAppChatRepository chats, WhatsAppHandoffWriter handoff, WhatsAppPersonTextBuilder texts, IMessageQueue queue, TimeProvider clock)
{
    private const int MaxAnswers = 50;

    internal async Task WriteAsync(WhatsAppChat chat, WhatsAppPersonDetails? details, CancellationToken ct)
    {
        if (details is not { NeedsPerson: true }) return;
        await handoff.WriteAsync(chat, WhatsAppNeedsPersonReason.RequestedPerson, await texts.PassAsync(chat, ct),
            clock.GetUtcNow().UtcDateTime, ct);
    }

    /// <summary>El envío de la respuesta terminó, bien o mal: el pase va por la cola, con la misma señal de la pregunta, y no en el envío.</summary>
    internal async Task RequestAsync(WhatsAppAssistantAction action, bool failed, CancellationToken ct)
    {
        if (action is { Kind: WhatsAppPersonActionKind.Answer, OutboxMessageId: { } outboxId }
            && WhatsAppPersonQuestionWriter.Read(action) is { NeedsPerson: true } details
            && (failed || await actions.IsSentAsync(outboxId, ct)))
            await queue.SendAsync(new AskWhatsAppPersonQuestion(action.TenantId, action.ChatId, details.MessageId), ct);
    }

    /// <summary>Con la pregunta ya atendida, mira si falta el pase. Mientras la respuesta se arma o se reintenta, todavía no; y se hace una vez.</summary>
    internal async Task FinishAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        if (await chats.GetByIdForUpdateAsync(chatId, ct) is not { } chat
            || await actions.FindPersonQuestionAsync(chatId, messageId, ct) is not { ConsolidatedAtUtc: not null } question
            || WhatsAppPersonQuestionWriter.Read(question) is not { NeedsPerson: true } details
            || await history.HasHandoffSinceAsync(chatId, question.DecidedAtUtc, ct)) return;
        var answers = (await actions.ListPersonRowsAsync(chatId, WhatsAppPersonActionKind.Answer, question.DecidedAtUtc, MaxAnswers, ct))
            .Where(row => WhatsAppPersonQuestionWriter.Read(row)?.MessageId == messageId).ToArray();
        if (answers.Length == 0) return;
        foreach (var answer in answers)
            if (answer is { ConsolidatedAtUtc: null, OutboxMessageId: { } outboxId } && !await actions.IsSentAsync(outboxId, ct)) return;
        await WriteAsync(chat, details, ct);
    }
}
