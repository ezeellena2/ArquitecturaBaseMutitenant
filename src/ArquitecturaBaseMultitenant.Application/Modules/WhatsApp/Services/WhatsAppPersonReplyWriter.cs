using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Manda lo que contesta el Asistente de un empleado, sea a una pregunta o a un botón. El texto va solo al envío cifrado: el chat, la copia
/// de Mensajes y la fila de la acción nunca lo reciben.
/// </summary>
internal sealed class WhatsAppPersonReplyWriter(IWhatsAppAssistantActionRepository actions, WhatsAppReplyIssuer issuer,
    WhatsAppConversationMessageWriter messages, WhatsAppPersonTextBuilder texts, IWhatsAppAssistantTurnReader history)
{
    internal const int MaxButtonTitle = 20;
    // El mismo mensaje puede tener además la pregunta y su respuesta, y cada fila ocupa un lugar.
    internal const int ConfirmPosition = 2000;
    internal const int ResultPosition = 2001;
    private const int MaxButtons = 3;
    private const int MaxPending = 50;

    /// <summary>Encola el envío cifrado y deja en el chat solo el texto fijo. False si ya no se puede contestar.</summary>
    internal async Task<bool> SendAsync(WhatsAppChat chat, WhatsAppAssistantAction action, WhatsAppPersonText text, DateTime nowUtc, CancellationToken ct)
    {
        if (await issuer.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window) return false;
        IReadOnlyList<string> titles = text.Buttons.Count > 0 ? text.Buttons
            : text.Choices.Count is > 0 and <= MaxButtons ? WhatsAppPersonTextBuilder.Titles(text.Choices, MaxButtonTitle) : [];
        var buttons = titles.Count == 0 ? null
            : titles.Select((title, index) => new WhatsAppReplyButton(WhatsAppAssistantButtonPayload.Create(action.Id, index), title)).ToArray();
        var rows = text.Choices.Count > MaxButtons
            ? WhatsAppPersonTextBuilder.Titles(text.Choices, WhatsAppOutboundMessage.MaxListRowTitle)
                .Select((title, index) => new WhatsAppReplyButton(WhatsAppDocumentChoicePayload.Create(action.Id, index), title)).ToArray() : null;
        var outboxId = issuer.IssueAssistant(chat, window.Value, text.Phone, buttons, tracked: true,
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
    internal async Task<bool> AnsweredEverythingAsync(WhatsAppChat chat, WhatsAppPersonDetails current, CancellationToken ct)
    {
        if (chat is not { WaitingSinceUtc: { } sinceUtc, NeedsPersonAtUtc: null }) return false;
        var sent = await actions.ListPersonRowsAsync(chat.Id, WhatsAppPersonActionKind.Answer, sinceUtc, MaxPending, ct);
        var results = await actions.ListPersonRowsAsync(chat.Id, WhatsAppPersonActionKind.Result, sinceUtc, MaxPending, ct);
        var answered = sent.Concat(results).Select(WhatsAppPersonQuestionWriter.Read).Append(current)
            .Where(row => row is { LeavesPending: false, Outcome: WhatsAppPersonOutcome.Answer or WhatsAppPersonOutcome.InApp or >= WhatsAppPersonOutcome.Saved })
            .SelectMany(row => row!.Messages).ToHashSet();
        var received = await history.ListInboundAsync(chat.Id, sinceUtc, MaxPending + 1, ct);
        return received.Count is > 0 and <= MaxPending
            && received.All(line => answered.Contains(line.Id) || line.Text is { } text && WhatsAppGuidancePolicy.IsGreeting(text));
    }

    internal static WhatsAppAssistantAction Decide(WhatsAppChat chat, Guid turnId, int position, string kind, WhatsAppPersonDetails? details, DateTime nowUtc) =>
        WhatsAppAssistantAction.Decide(chat.Id, turnId, position, kind, null, null,
            new WhatsAppAssistantActionDetails(null, null, null) { Person = details }.Write(), nowUtc);
}
