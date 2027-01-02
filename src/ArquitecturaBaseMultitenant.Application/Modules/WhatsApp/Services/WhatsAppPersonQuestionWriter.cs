using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Qué hacer con un mensaje: avisar algo, llevarlo al Asistente de la persona o nada.</summary>
internal enum WhatsAppPersonStep { None, Consent, Attended, Ask }

/// <summary>
/// Escribe cada paso de la pregunta de un empleado con el chat bloqueado. El texto de la respuesta va solo al envío cifrado: el chat, la
/// copia de Mensajes y la fila de la acción nunca lo reciben.
/// </summary>
internal sealed class WhatsAppPersonQuestionWriter(IWhatsAppChatRepository chats, IWhatsAppAssistantActionRepository actions,
    WhatsAppReplyIssuer replies, WhatsAppConversationMessageWriter messages, WhatsAppPersonTextBuilder texts, IMessageQueue queue, TimeProvider clock)
{
    internal const int MaxButtonTitle = 20;
    private const int MaxButtons = 3;
    private const int MaxInteractiveBody = 1024;

    /// <summary>False si el mensaje sigue además su camino de hoy; true si la ráfaga quedó atendida.</summary>
    internal async Task<Result<bool>> ApplyAsync(RunWhatsAppAssistantTurn burst, WhatsAppPersonContext context, WhatsAppPersonStep step, CancellationToken ct)
    {
        if (await chats.GetByIdForUpdateAsync(burst.ChatId, ct) is not { } chat || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, burst)) return true;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (step == WhatsAppPersonStep.Ask)
        {
            if (await actions.GetPersonQuestionForUpdateAsync(chat.Id, burst.MessageId, ct) is null)
            {
                var details = new WhatsAppPersonDetails(context.Access.Grant!, burst.MessageId)
                {
                    Selection = context.Selection,
                    StartedWaiting = WaitsOnlyForThis(chat, context),
                };
                actions.Add(Decide(chat, burst.MessageId, 0, WhatsAppPersonActionKind.Question, details, nowUtc));
                await queue.SendAsync(new AskWhatsAppPersonQuestion(burst.TenantId, chat.Id, burst.MessageId), ct);
            }
            chat.CompleteAssistantBurst(burst.MessageId, burst.DueAtUtc, burst.Manual);
            return true;
        }

        var (kind, text) = step == WhatsAppPersonStep.Consent
            ? (context.Access.PendingTerms ? WhatsAppPersonActionKind.Terms : WhatsAppPersonActionKind.Consent,
                await texts.ConsentAsync(chat, context.Access.PendingTerms, ct))
            : (WhatsAppPersonActionKind.Attended, await texts.AttendedAsync(chat, ct));
        // El aviso no ocupa el lugar del mensaje: su fila lleva un identificador propio y el mensaje puede contestarse después.
        await SendAsync(chat, Decide(chat, Guid.CreateVersion7(), 0, kind, null, nowUtc), text, nowUtc, ct);
        if (step != WhatsAppPersonStep.Consent || burst.Manual) return false;
        chat.CompleteAssistantBurst(burst.MessageId, burst.DueAtUtc);
        return true;
    }

    /// <summary>La pregunta ya es un turno, o no se pudo admitir y se explica por qué. Sin explicación, el permiso se cortó y no sale nada.</summary>
    internal async Task<Result> SettleAsync(Guid chatId, Guid messageId, WhatsAppPersonOutcome? outcome, Error? reason, CancellationToken ct)
    {
        if (await chats.GetByIdForUpdateAsync(chatId, ct) is not { } chat
            || await actions.GetPersonQuestionForUpdateAsync(chatId, messageId, ct) is not { ConsolidatedAtUtc: null } question
            || Read(question) is not { } details) return Result.Success();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        question.TryConsolidate(nowUtc);
        if (outcome is { } explained)
            await SendAsync(chat, Decide(chat, messageId, 1, WhatsAppPersonActionKind.Answer, details with { Outcome = explained }, nowUtc),
                await texts.OutcomeAsync(chat, explained, null, reason, ct), nowUtc, ct);
        return Result.Success();
    }

    /// <summary>Una sola entrega por turno. Después sigue con la pregunta que esperaba a que terminara esta.</summary>
    internal async Task<Result> DeliverAsync(LinkedPersonTurn receipt, WhatsAppPersonOutcome? outcome, LinkedPersonAnswer? answer, CancellationToken ct)
    {
        var chatId = receipt.Origin.ChatId;
        if (await chats.GetByIdForUpdateAsync(chatId, ct) is not { } chat) return Result.Success();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (outcome is { } sent && !await actions.HasAppliedTurnAsync(chatId, receipt.TurnId, ct))
        {
            var question = await actions.GetPersonQuestionForUpdateAsync(chatId, receipt.RequestId, ct);
            var details = new WhatsAppPersonDetails(new(receipt.TenantId, chatId, receipt.AccountId, receipt.Origin.PeriodId, receipt.Origin.PhoneId,
                receipt.Origin.AllowedAtUtc), receipt.RequestId)
            {
                ConversationId = receipt.ConversationId,
                TurnId = receipt.TurnId,
                Outcome = sent,
            };
            var text = sent == WhatsAppPersonOutcome.Answer ? await texts.AnswerAsync(chat, answer!, receipt.ConversationId, ct)
                : await texts.OutcomeAsync(chat, sent, receipt.ConversationId, null, ct);
            var delivered = await SendAsync(chat, Decide(chat, receipt.TurnId, 0, WhatsAppPersonActionKind.Answer, details, nowUtc), text, nowUtc, ct);
            if (delivered && question is not null && sent is WhatsAppPersonOutcome.Answer or WhatsAppPersonOutcome.InApp
                && await chats.GetMessageAsync(chatId, receipt.RequestId, ct) is { } asked)
                chat.CompletePrivateQuestion(asked.CreatedAtUtc, Read(question!)?.StartedWaiting ?? false);
        }
        if (await actions.FindWaitingPersonQuestionAsync(chatId, ct) is { } next)
            await queue.SendAsync(new AskWhatsAppPersonQuestion(receipt.TenantId, chatId, next), ct);
        return Result.Success();
    }

    /// <summary>
    /// Al salir ya no se puede mandar lo que se había armado: el permiso de un dato cambió o el número pasó a estar también en un celular.
    /// Lo reemplaza un aviso sin datos.
    /// </summary>
    internal async Task ReplaceAsync(WhatsAppChat chat, WhatsAppAssistantAction action, WhatsAppPersonDetails details, WhatsAppPersonOutcome outcome,
        CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (!action.TryConsolidate(nowUtc)) return;
        await SendAsync(chat, Decide(chat, action.TurnId, action.Position + 1, WhatsAppPersonActionKind.Answer, details with { Outcome = outcome }, nowUtc),
            await texts.OutcomeAsync(chat, outcome, details.ConversationId, null, ct), nowUtc, ct);
    }

    /// <summary>La persona lo acaba de permitir: lo último que escribió, si tiene menos de una hora, vuelve a esperar su turno.</summary>
    internal async Task<DateTime?> RearmAsync(Guid chatId, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (await chats.GetByIdForUpdateAsync(chatId, ct) is not { Inbox: WhatsAppInbox.Internal, AssistantBurstMessageId: null } chat
            || await chats.GetLastInboundAsync(chatId, ct) is not { } last || last.CreatedAtUtc <= nowUtc.AddHours(-1)
            || await actions.GetPersonQuestionForUpdateAsync(chatId, last.Id, ct) is not null) return null;
        return chat.ScheduleAssistantBurst(last.Id, nowUtc, null, chat.AttentionMode == WhatsAppAttentionMode.Person);
    }

    private async Task<bool> SendAsync(WhatsAppChat chat, WhatsAppAssistantAction action, WhatsAppPersonText text, DateTime nowUtc, CancellationToken ct)
    {
        if (await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window) return false;
        var interactive = text.Choices.Count > 0 && text.Phone.Length <= MaxInteractiveBody;
        var buttons = interactive && text.Choices.Count <= MaxButtons
            ? WhatsAppPersonTextBuilder.Titles(text.Choices, MaxButtonTitle)
                .Select((title, index) => new WhatsAppReplyButton(WhatsAppAssistantButtonPayload.Create(action.Id, index), title)).ToArray() : null;
        var rows = interactive && buttons is null
            ? WhatsAppPersonTextBuilder.Titles(text.Choices, WhatsAppOutboundMessage.MaxListRowTitle)
                .Select((title, index) => new WhatsAppReplyButton(WhatsAppDocumentChoicePayload.Create(action.Id, index), title)).ToArray() : null;
        var outboxId = replies.IssueAssistant(chat, window.Value, text.Phone, buttons, tracked: true,
            rows is null ? null : await texts.ListButtonAsync(chat, ct), rows);
        var message = await messages.AddPrivateReplyAsync(chat, text.Chat ?? await texts.PrivateReplyAsync(ct), outboxId, nowUtc, ct);
        action.SealDelivery(message.Id, outboxId);
        actions.Add(action);
        return true;
    }

    /// <summary>Nada sin contestar antes de esta pregunta, salvo un saludo: contestarla termina la espera.</summary>
    private static bool WaitsOnlyForThis(WhatsAppChat chat, WhatsAppPersonContext context) =>
        chat.WaitingSinceUtc is not { } sinceUtc || context.History.All(item => !item.IsIncoming || item.Id == context.Trigger.Id
            || item.AtUtc < sinceUtc.AddSeconds(-1) || WhatsAppGuidancePolicy.IsGreeting(item.Text));

    internal static WhatsAppPersonDetails? Read(WhatsAppAssistantAction action) => WhatsAppAssistantActionDetails.Read(action.Details)?.Person;

    private static WhatsAppAssistantAction Decide(WhatsAppChat chat, Guid turnId, int position, string kind, WhatsAppPersonDetails? details, DateTime nowUtc) =>
        WhatsAppAssistantAction.Decide(chat.Id, turnId, position, kind, null, null,
            new WhatsAppAssistantActionDetails(null, null, null) { Person = details }.Write(), nowUtc);
}
