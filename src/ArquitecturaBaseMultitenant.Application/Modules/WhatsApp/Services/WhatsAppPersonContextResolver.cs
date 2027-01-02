using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Un mensaje de Internos con lo que hace falta para decidir si va al Asistente de quien lo escribió.</summary>
internal sealed record WhatsAppPersonContext(WhatsAppChat Chat, ConversationTurnMessage Trigger, IReadOnlyList<ConversationTurnMessage> History,
    WhatsAppPersonAccess Access)
{
    /// <summary>Lo último que recibió fue de su Asistente, hace menos de una hora.</summary>
    public bool FollowsAnswer { get; init; }
    public LinkedPersonSelection? Selection { get; init; }
    public bool ConsentNoticed { get; init; }
    public bool AttendedNoticed { get; init; }
    public override string ToString() => nameof(WhatsAppPersonContext);
}

/// <summary>Junta el contexto sin clasificar ni escribir. Devuelve null cuando el mensaje sigue como hoy.</summary>
internal sealed class WhatsAppPersonContextResolver(ILinkedChannelCapabilityReadOnlyScope accounts, IWhatsAppAssistantTurnReader history,
    IWhatsAppAssistantActionRepository actions, TimeProvider clock)
{
    private static readonly TimeSpan FollowWindow = TimeSpan.FromHours(1);
    private static readonly TimeSpan DailyNotice = TimeSpan.FromDays(1);

    internal async Task<WhatsAppPersonContext?> ReadAsync(WhatsAppChat chat, Guid messageId, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (chat is not { Inbox: WhatsAppInbox.Internal, MemberUserId: { } member } || !chat.IsWindowOpen(nowUtc)) return null;
        var access = await accounts.RunForLinkedAccountAsync<WhatsAppPersonAccessResolver, WhatsAppPersonAccess>(member,
            (resolver, token) => resolver.ReadAsync(chat.Id, member, token), ct);
        if (access.IsFailure || !access.Value.Offered) return null;

        var recent = await history.ListHistoryAsync(chat.Id, messageId, nowUtc - WhatsAppChatBase.Window, ct);
        if (recent.FirstOrDefault(item => item.IsIncoming) is not { } trigger || trigger.Id != messageId || string.IsNullOrWhiteSpace(trigger.Text)
            || WhatsAppGuidancePolicy.IsGreeting(trigger.Text) || ConversationCasePolicy.RequestsPerson(trigger.Text)) return null;

        var context = new WhatsAppPersonContext(chat, trigger, [.. recent.Reverse()], access.Value);
        if (access.Value.Grant is null)
        {
            // Atendido por personas, el enlace llega una sola vez. Con el asistente de Internos, hasta una vez por día.
            var notice = await actions.FindLatestAsync(chat.Id,
                access.Value.PendingTerms ? WhatsAppPersonActionKind.Terms : WhatsAppPersonActionKind.Consent, ct);
            return context with
            {
                ConsentNoticed = notice is not null && (chat.AttentionMode == WhatsAppAttentionMode.Person || notice.DecidedAtUtc > nowUtc - DailyNotice),
            };
        }
        if (access.Value.Attended)
        {
            var notice = await actions.FindLatestAsync(chat.Id, WhatsAppPersonActionKind.Attended, ct);
            return context with { AttendedNoticed = notice is not null && notice.DecidedAtUtc >= (chat.TakenAtUtc ?? chat.NeedsPersonAtUtc ?? notice.DecidedAtUtc) };
        }
        return await FollowAsync(context, member, ct);
    }

    private async Task<WhatsAppPersonContext> FollowAsync(WhatsAppPersonContext context, Guid member, CancellationToken ct)
    {
        var last = context.History.LastOrDefault(item => !item.IsIncoming);
        if (last is null || last.AtUtc < context.Trigger.AtUtc - FollowWindow
            || await actions.FindByMessageAsync(context.Chat.Id, last.Id, ct) is not { Kind: WhatsAppPersonActionKind.Answer } action) return context;
        var following = context with { FollowsAnswer = true };
        if (WhatsAppAssistantActionDetails.Read(action.Details)?.Person is not { Outcome: WhatsAppPersonOutcome.Answer } details
            || details.Receipt() is not { } receipt) return following;

        // Las opciones se releen con su permiso de ahora: la que ya no puede ver no se puede elegir.
        var answer = await accounts.RunForLinkedAccountAsync<WhatsAppLinkedQuestionRequester, LinkedPersonAnswer>(member,
            (requester, token) => requester.ReadAsync(receipt, token), ct);
        return answer is { IsSuccess: true, Value.Choices: { Count: > 0 } choices } && Choose(choices, context.Trigger.Text) is { } chosen
            ? following with { Selection = new(answer.Value.MessageId, chosen.Id) } : following;
    }

    /// <summary>El número de la lista, el botón tocado o una parte del nombre que señala a una sola opción.</summary>
    internal static LinkedPersonChoice? Choose(IReadOnlyList<LinkedPersonChoice> choices, string text)
    {
        var written = Fold(text);
        if (int.TryParse(written, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number))
            return number >= 1 && number <= choices.Count ? choices[number - 1] : null;
        foreach (var length in new[] { WhatsAppPersonQuestionWriter.MaxButtonTitle, WhatsAppOutboundMessage.MaxListRowTitle })
        {
            var index = Array.FindIndex(WhatsAppPersonTextBuilder.Titles(choices, length), title => Fold(title) == written);
            if (index >= 0) return choices[index];
        }
        return written.Length < 2 ? null
            : choices.Where(choice => Fold(choice.Label).Contains(written, StringComparison.Ordinal)).Take(2).ToArray() is [var only] ? only : null;
    }

    private static string Fold(string value) => IdentifierNormalizer.FoldDiacritics(value, collapseWhitespace: true).Trim(' ', '.', ',', '¿', '?', '¡', '!');
}
