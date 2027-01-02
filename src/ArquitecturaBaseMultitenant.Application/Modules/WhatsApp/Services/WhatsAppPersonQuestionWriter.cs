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
    WhatsAppReplyIssuer replies, WhatsAppConversationMessageWriter messages, WhatsAppPersonTextBuilder texts, IWhatsAppAssistantTurnReader history,
    WhatsAppPersonHandoffWriter people, IMessageQueue queue, TimeProvider clock)
{
    internal const int MaxButtonTitle = 20;
    private const int MaxButtons = 3;
    // El mismo mensaje puede tener además un borrador o la respuesta del bot, que se numeran desde cero.
    private const int QuestionPosition = 1000;
    private const int MaxPending = 50;
    private static readonly TimeSpan LateRetry = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan FirstRetry = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LastRetry = TimeSpan.FromHours(1);

    /// <summary>False si el mensaje sigue además su camino de hoy; true si la ráfaga quedó atendida.</summary>
    internal async Task<Result<bool>> ApplyAsync(RunWhatsAppAssistantTurn burst, WhatsAppPersonContext context, WhatsAppPersonStep step, bool mixed,
        CancellationToken ct)
    {
        if (await chats.GetByIdForUpdateAsync(burst.ChatId, ct) is not { } chat || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, burst)) return true;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (step == WhatsAppPersonStep.Ask)
        {
            if (await actions.GetPersonQuestionForUpdateAsync(chat.Id, burst.MessageId, ct) is null)
                await AskAsync(new(burst.TenantId, chat.Id, burst.MessageId), chat, context, mixed, burst.Manual, nowUtc, ct);
            chat.CompleteAssistantBurst(burst.MessageId, burst.DueAtUtc, burst.Manual);
            return true;
        }

        var (kind, text) = step == WhatsAppPersonStep.Consent
            ? (context.Access.PendingTerms ? WhatsAppPersonActionKind.Terms : WhatsAppPersonActionKind.Consent,
                await texts.ConsentAsync(chat, context.Access.PendingTerms, waits: burst.Manual, ct))
            : (WhatsAppPersonActionKind.Attended, await texts.AttendedAsync(chat, ct));
        // El aviso no ocupa el lugar del mensaje: su fila lleva un identificador propio. Contesta además quien contesta hoy.
        var notice = new WhatsAppAssistantActionDetails(null, null, null) { PersonNotice = step == WhatsAppPersonStep.Consent ? context.Access.Notice : null };
        await SendAsync(chat, WhatsAppAssistantAction.Decide(chat.Id, Guid.CreateVersion7(), 0, kind, null, null, notice.Write(), nowUtc), text, nowUtc, ct);
        return false;
    }

    /// <summary>Sin decidir todavía, o con otra ráfaga por atender en el chat, vuelve un rato después. Si otra pregunta ya se lo llevó, no hace nada.</summary>
    internal async Task<Result> ApplyLateAsync(AskWhatsAppPersonQuestion ask, WhatsAppPersonContext context, (WhatsAppPersonStep Step, bool Mixed)? decided,
        CancellationToken ct)
    {
        if (await chats.GetByIdForUpdateAsync(ask.ChatId, ct) is not { } chat) return Result.Success();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (decided is null || chat.HasAssistantBurstDue)
        {
            var due = (chat.TurnDueAtUtc ?? nowUtc) - nowUtc;
            await queue.SendAsync(ask, (due > TimeSpan.Zero ? due : TimeSpan.Zero) + LateRetry, ct);
            return Result.Success();
        }
        var asked = await actions.ListPersonRowsAsync(chat.Id, WhatsAppPersonActionKind.Question, context.Trigger.AtUtc, MaxPending, ct);
        if (decided is { Step: WhatsAppPersonStep.Ask, Mixed: var mixed }
            && !asked.Any(row => row.TurnId == context.Trigger.Id || Read(row)?.Messages.Contains(context.Trigger.Id) == true))
            await AskAsync(ask, chat, context, mixed, chat.AttentionMode == WhatsAppAttentionMode.Person, nowUtc, ct);
        return Result.Success();
    }

    private async Task AskAsync(AskWhatsAppPersonQuestion ask, WhatsAppChat chat, WhatsAppPersonContext context, bool mixed, bool manual, DateTime nowUtc,
        CancellationToken ct)
    {
        var details = new WhatsAppPersonDetails(context.Access.Grant!, context.Trigger.Id)
        {
            Selection = context.Selection,
            Messages = [.. context.Burst.Select(message => message.Id)],
            LeavesPending = mixed || context.RequestsPerson,
            NeedsPerson = context.RequestsPerson && !manual,
        };
        actions.Add(Decide(chat, context.Trigger.Id, QuestionPosition, WhatsAppPersonActionKind.Question, details, nowUtc));
        await queue.SendAsync(ask, ct);
    }

    /// <summary>
    /// La pregunta ya es un turno, o no se pudo admitir y se explica por qué. Sin explicación, el permiso se cortó y no sale nada. La que no se
    /// admitió no tiene un cierre que avise: despierta acá a la siguiente.
    /// </summary>
    internal async Task<Result> SettleAsync(AskWhatsAppPersonQuestion ask, Guid messageId, WhatsAppPersonOutcome? outcome, Error? reason, CancellationToken ct)
    {
        if (await chats.GetByIdForUpdateAsync(ask.ChatId, ct) is not { } chat
            || await actions.GetPersonQuestionForUpdateAsync(chat.Id, messageId, ct) is not { ConsolidatedAtUtc: null } question) return Result.Success();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        question.TryConsolidate(nowUtc);
        if (reason is null) return Result.Success();
        var details = Read(question);
        var explained = details is not null && outcome is { } why
            && await SendAsync(chat, Decide(chat, messageId, QuestionPosition + 1, WhatsAppPersonActionKind.Answer, details with { Outcome = why }, nowUtc),
                await texts.OutcomeAsync(chat, why, null, reason, ct), nowUtc, ct);
        if (!explained) await people.WriteAsync(chat, details, ct);
        await WakeNextAsync(ask.TenantId, chat.Id, messageId, nowUtc, ct);
        return Result.Success();
    }

    /// <summary>La pregunta ya se atendió. Solo puede faltar el pase a una persona que pidió en los mismos mensajes.</summary>
    internal async Task<Result> FinishAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        await people.FinishAsync(chatId, messageId, ct);
        return Result.Success();
    }

    /// <summary>
    /// La anterior se sigue contestando y su cierre despierta a esta. Por si ese cierre no llega (la persona borró la conversación), vuelve sola
    /// cada vez más tarde, hasta que se cierra la ventana de 24 horas. Repetirla no hace nada si ya se atendió.
    /// </summary>
    internal async Task<Result> WaitAsync(AskWhatsAppPersonQuestion ask, Guid messageId, CancellationToken ct)
    {
        if (await chats.GetByIdForUpdateAsync(ask.ChatId, ct) is null
            || await actions.GetPersonQuestionForUpdateAsync(ask.ChatId, messageId, ct) is not { ConsolidatedAtUtc: null } question) return Result.Success();
        var waited = clock.GetUtcNow().UtcDateTime - question.DecidedAtUtc;
        await queue.SendAsync(ask, waited < FirstRetry ? FirstRetry : waited > LastRetry ? LastRetry : waited, ct);
        return Result.Success();
    }

    /// <summary>Una sola entrega por turno. Después sigue con la pregunta que esperaba a que terminara esta.</summary>
    internal async Task<Result> DeliverAsync(LinkedPersonTurn receipt, WhatsAppPersonOutcome? outcome, LinkedPersonAnswer? answer, CancellationToken ct)
    {
        var chatId = receipt.Origin.ChatId;
        if (await chats.GetByIdForUpdateAsync(chatId, ct) is not { } chat) return Result.Success();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var asked = await actions.GetPersonQuestionForUpdateAsync(chatId, receipt.RequestId, ct) is { } question ? Read(question) : null;
        if (outcome is { } sent && !await actions.HasAppliedTurnAsync(chatId, receipt.TurnId, ct))
        {
            var details = new WhatsAppPersonDetails(new(receipt.TenantId, chatId, receipt.AccountId, receipt.Origin.PeriodId, receipt.Origin.PhoneId,
                receipt.Origin.AllowedAtUtc), receipt.RequestId)
            {
                ConversationId = receipt.ConversationId,
                TurnId = receipt.TurnId,
                Outcome = sent,
                Messages = asked?.Messages ?? [],
                LeavesPending = asked?.LeavesPending ?? true,
                NeedsPerson = asked?.NeedsPerson ?? false,
            };
            var text = sent == WhatsAppPersonOutcome.Answer ? await texts.AnswerAsync(chat, answer!, receipt.ConversationId, ct)
                : await texts.OutcomeAsync(chat, sent, receipt.ConversationId, null, ct);
            var delivered = await SendAsync(chat, Decide(chat, receipt.TurnId, 0, WhatsAppPersonActionKind.Answer, details, nowUtc), text, nowUtc, ct);
            if (delivered && await AnsweredEverythingAsync(chat, details, ct)) chat.CompletePrivateAnswers();
            // Con una respuesta en camino, el pase a una persona espera a que termine de salir.
            if (!delivered) await people.WriteAsync(chat, details, ct);
        }
        else if (outcome is null) await people.WriteAsync(chat, asked, ct);
        await WakeNextAsync(receipt.TenantId, chatId, receipt.RequestId, nowUtc, ct);
        return Result.Success();
    }

    private async Task WakeNextAsync(Guid? organization, Guid chatId, Guid settledMessageId, DateTime nowUtc, CancellationToken ct)
    {
        if (await actions.FindWaitingPersonQuestionAsync(chatId, nowUtc - WhatsAppChatBase.Window, settledMessageId, ct) is { } next)
            await queue.SendAsync(new AskWhatsAppPersonQuestion(organization, chatId, next), ct);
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

    /// <summary>
    /// La persona lo acaba de permitir. El aviso cumplió: si después lo corta, le corresponde otro. Lo último que escribió, si tiene menos de una
    /// hora y nadie se lo contestó, vuelve a esperar su turno.
    /// </summary>
    internal async Task<DateTime?> RearmAsync(Guid chatId, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        // La fila antes que el chat, como al enviarla.
        if (await actions.FindLatestAsync(chatId, WhatsAppPersonActionKind.Consent, ct) is { ConsolidatedAtUtc: null } notice)
            (await actions.GetForUpdateAsync(chatId, notice.Id, ct))?.TryConsolidate(nowUtc);
        if (await chats.GetByIdForUpdateAsync(chatId, ct) is not { Inbox: WhatsAppInbox.Internal, AssistantBurstMessageId: null } chat
            || await chats.GetLastInboundAsync(chatId, ct) is not { } last || last.CreatedAtUtc <= nowUtc.AddHours(-1)
            || await actions.HasAppliedTurnAsync(chatId, last.Id, ct) || await history.HasPersonReplySinceAsync(chatId, last.CreatedAtUtc, ct)) return null;
        return chat.ScheduleAssistantBurst(last.Id, nowUtc, null, chat.AttentionMode == WhatsAppAttentionMode.Person);
    }

    private async Task<bool> SendAsync(WhatsAppChat chat, WhatsAppAssistantAction action, WhatsAppPersonText text, DateTime nowUtc, CancellationToken ct)
    {
        if (await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window) return false;
        var buttons = text.Choices.Count is > 0 and <= MaxButtons
            ? WhatsAppPersonTextBuilder.Titles(text.Choices, MaxButtonTitle)
                .Select((title, index) => new WhatsAppReplyButton(WhatsAppAssistantButtonPayload.Create(action.Id, index), title)).ToArray() : null;
        var rows = text.Choices.Count > MaxButtons
            ? WhatsAppPersonTextBuilder.Titles(text.Choices, WhatsAppOutboundMessage.MaxListRowTitle)
                .Select((title, index) => new WhatsAppReplyButton(WhatsAppDocumentChoicePayload.Create(action.Id, index), title)).ToArray() : null;
        var outboxId = replies.IssueAssistant(chat, window.Value, text.Phone, buttons, tracked: true,
            rows is null ? null : await texts.ListButtonAsync(chat, ct), rows);
        var message = await messages.AddPrivateReplyAsync(chat, text.Chat ?? await texts.PrivateReplyAsync(ct), outboxId, nowUtc, ct);
        action.SealDelivery(message.Id, outboxId);
        actions.Add(action);
        return true;
    }

    /// <summary>
    /// Todo lo que llegó desde que el chat espera, de cualquier tipo, ya lo contestó el Asistente de la persona o era un saludo. Con más
    /// mensajes de los que se miran, o si se derivó a una persona, sigue esperando.
    /// </summary>
    private async Task<bool> AnsweredEverythingAsync(WhatsAppChat chat, WhatsAppPersonDetails current, CancellationToken ct)
    {
        if (chat is not { WaitingSinceUtc: { } sinceUtc, NeedsPersonAtUtc: null }) return false;
        var answered = (await actions.ListPersonRowsAsync(chat.Id, WhatsAppPersonActionKind.Answer, sinceUtc, MaxPending, ct)).Select(Read).Append(current)
            .Where(row => row is { LeavesPending: false, Outcome: WhatsAppPersonOutcome.Answer or WhatsAppPersonOutcome.InApp })
            .SelectMany(row => row!.Messages).ToHashSet();
        var received = await history.ListInboundAsync(chat.Id, sinceUtc, MaxPending + 1, ct);
        return received.Count is > 0 and <= MaxPending
            && received.All(line => answered.Contains(line.Id) || line.Text is { } text && WhatsAppGuidancePolicy.IsGreeting(text));
    }

    internal static WhatsAppPersonDetails? Read(WhatsAppAssistantAction action) => WhatsAppAssistantActionDetails.Read(action.Details)?.Person;

    private static WhatsAppAssistantAction Decide(WhatsAppChat chat, Guid turnId, int position, string kind, WhatsAppPersonDetails? details, DateTime nowUtc) =>
        WhatsAppAssistantAction.Decide(chat.Id, turnId, position, kind, null, null,
            new WhatsAppAssistantActionDetails(null, null, null) { Person = details }.Write(), nowUtc);
}
