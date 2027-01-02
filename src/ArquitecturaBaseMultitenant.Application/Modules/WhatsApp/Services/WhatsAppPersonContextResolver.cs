using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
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
    /// <summary>Lo que escribió de corrido, con <c>Trigger</c> al final. Se clasifica y se contesta junto.</summary>
    public required IReadOnlyList<ConversationTurnMessage> Burst { get; init; }
    /// <summary>En la ráfaga también pidió hablar con una persona.</summary>
    public bool RequestsPerson { get; init; }
    /// <summary>Lo último que recibió fue de su Asistente, hace menos de una hora.</summary>
    public bool FollowsAnswer { get; init; }
    public LinkedPersonSelection? Selection { get; init; }
    /// <summary>Tocó «Cambiar algo»: lo que escribe ahora es la corrección, aunque por sí solo no lo parezca.</summary>
    public bool ExpectsChange { get; init; }
    /// <summary>Contestó «sí» a una propuesta que se confirma con un botón: su mensaje y el título de la acción.</summary>
    public (WhatsAppPersonDetails Card, string Title)? Reminder { get; init; }
    public bool ConsentNoticed { get; init; }
    public bool AttendedNoticed { get; init; }
    public override string ToString() => nameof(WhatsAppPersonContext);
}

/// <summary>Junta el contexto sin clasificar ni escribir. Devuelve null cuando el mensaje sigue como hoy. Apagado no abre ningún alcance.</summary>
internal sealed class WhatsAppPersonContextResolver(ILinkedChannelCapabilityReadOnlyScope accounts, IWhatsAppAssistantTurnReader history,
    IWhatsAppAssistantActionRepository actions, IWhatsAppChatRepository chats, IEnumerable<IEmployeeAssistantConsent> employees, TimeProvider clock)
{
    private static readonly TimeSpan FollowWindow = TimeSpan.FromHours(1);
    private static readonly TimeSpan DailyNotice = TimeSpan.FromDays(1);

    internal async Task<WhatsAppPersonContext?> ReadAsync(WhatsAppChat chat, Guid messageId, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (chat is not { Inbox: WhatsAppInbox.Internal, MemberUserId: { } member } || !chat.IsWindowOpen(nowUtc)
            || employees.SingleOrDefault() is not { } employee || !await employee.IsEnabledAsync(ct)) return null;
        var access = await accounts.RunForLinkedAccountAsync<WhatsAppPersonAccessResolver, WhatsAppPersonAccess>(member,
            (resolver, token) => resolver.ReadAsync(chat.Id, member, token), ct);
        if (access.IsFailure || !access.Value.Offered) return null;

        // Lo que llegó después es otra cosa: un botón que ya se atendió, o el texto que siguió a un audio que tardó en transcribirse.
        var recent = await history.ListHistoryUntilAsync(chat.Id, messageId, nowUtc - WhatsAppChatBase.Window, ct);
        if (recent.FirstOrDefault(item => item.IsIncoming) is not { } trigger || trigger.Id != messageId || string.IsNullOrWhiteSpace(trigger.Text)) return null;
        var burst = await BurstAsync(chat.Id, trigger, ct);
        var said = burst.Where(message => !WhatsAppGuidancePolicy.IsGreeting(message.Text)).ToArray();
        var requests = said.Count(message => ConversationCasePolicy.RequestsPerson(message.Text));
        // Un saludo o solo pedir una persona siguen como siempre.
        if (requests == said.Length) return null;

        var together = burst.Select(message => message.Id).ToHashSet();
        var context = new WhatsAppPersonContext(chat, trigger, [.. recent.Where(message => !together.Contains(message.Id)).Reverse(), .. burst], access.Value)
        {
            Burst = burst,
            RequestsPerson = requests > 0,
        };
        if (access.Value.Grant is null)
        {
            // Una vez por versión del aviso o de los términos y por período en la organización. Permitirlo cierra el aviso: si después lo corta,
            // recibe otro. Con el asistente de Internos se repite, hasta una vez por día.
            var notice = await actions.FindLatestAsync(chat.Id,
                access.Value.PendingTerms ? WhatsAppPersonActionKind.Terms : WhatsAppPersonActionKind.Consent, ct);
            return context with
            {
                ConsentNoticed = notice is { ConsolidatedAtUtc: null }
                    && WhatsAppAssistantActionDetails.Read(notice.Details)?.PersonNotice == access.Value.Notice
                    && (chat.AttentionMode == WhatsAppAttentionMode.Person || notice.DecidedAtUtc > nowUtc - DailyNotice),
            };
        }
        if (access.Value.Attended)
        {
            var notice = await actions.FindLatestAsync(chat.Id, WhatsAppPersonActionKind.Attended, ct);
            return context with { AttendedNoticed = notice is not null && notice.DecidedAtUtc >= (chat.TakenAtUtc ?? chat.NeedsPersonAtUtc ?? notice.DecidedAtUtc) };
        }
        return await FollowAsync(context, member, ct);
    }

    /// <summary>
    /// Un audio que se terminó de transcribir cuando ya había otro mensaje después. Solo interesa si todavía le toca a su Asistente: con el
    /// permiso dado, sin una persona atendiendo y sin que alguien haya contestado desde entonces.
    /// </summary>
    internal async Task<WhatsAppPersonContext?> ReadLateAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
        await chats.FindForAssistantTurnAsync(chatId, ct) is { } chat
        && await ReadAsync(chat, messageId, ct) is { Trigger.Kind: ConversationInputKind.Audio, Access: { Grant: not null, Attended: false } } context
        && !await history.HasPersonReplySinceAsync(chatId, context.Trigger.AtUtc, ct) ? context : null;

    private async Task<IReadOnlyList<ConversationTurnMessage>> BurstAsync(Guid chatId, ConversationTurnMessage trigger, CancellationToken ct)
    {
        var sinceUtc = trigger.AtUtc - WhatsAppPersonBurstPolicy.MaxLength;
        var lines = await history.ListInboundAsync(chatId, sinceUtc, WhatsAppPersonBurstPolicy.MaxLines, ct);
        var asked = (await actions.ListPersonRowsAsync(chatId, WhatsAppPersonActionKind.Question, sinceUtc, WhatsAppPersonBurstPolicy.MaxLines, ct))
            .SelectMany(row => WhatsAppPersonQuestionWriter.Read(row)?.Messages ?? []).ToHashSet();
        return WhatsAppPersonBurstPolicy.Select(lines, trigger, asked);
    }

    private async Task<WhatsAppPersonContext> FollowAsync(WhatsAppPersonContext context, Guid member, CancellationToken ct)
    {
        var last = context.History.LastOrDefault(item => !item.IsIncoming);
        if (last is null || last.AtUtc < context.Trigger.AtUtc - FollowWindow
            || await actions.FindByMessageAsync(context.Chat.Id, last.Id, ct) is not { Kind: WhatsAppPersonActionKind.Answer or WhatsAppPersonActionKind.Result } action) return context;
        var following = context with { FollowsAnswer = true };
        if (WhatsAppPersonQuestionWriter.Read(action) is not { } details) return following;
        if (details.Outcome == WhatsAppPersonOutcome.Change) return following with { ExpectsChange = true };
        var confirms = details.ProposalId is not null && context.Burst.All(message => WhatsAppGuidancePolicy.IsAffirmation(message.Text));
        if (!confirms && (details.Outcome != WhatsAppPersonOutcome.Answer || details.ProposalId is not null)
            || details.Receipt() is not { } receipt) return following;

        // Las opciones se releen con su permiso de ahora: la que ya no puede ver no se puede elegir.
        var answer = await accounts.RunForLinkedAccountAsync<WhatsAppLinkedQuestionRequester, LinkedPersonAnswer>(member,
            (requester, token) => requester.ReadAsync(receipt, token), ct);
        if (confirms)
            return answer is { IsSuccess: true, Value.Proposal: { State: LinkedPersonProposalState.Confirmable } proposal } && proposal.Id == details.ProposalId
                ? following with { Reminder = (details, proposal.Title) } : following;
        return answer is { IsSuccess: true, Value.Choices: { Count: > 0 } choices } && Choose(choices, context.Trigger.Text) is { } chosen
            ? following with { Selection = new(answer.Value.MessageId, chosen.Id) } : following;
    }

    /// <summary>El número de la lista, el botón tocado o palabras enteras del nombre que señalan a una sola opción.</summary>
    internal static LinkedPersonChoice? Choose(IReadOnlyList<LinkedPersonChoice> choices, string text)
    {
        var written = Fold(text);
        if (int.TryParse(written, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number))
            return number >= 1 && number <= choices.Count ? choices[number - 1] : null;
        foreach (var length in new[] { WhatsAppPersonReplyWriter.MaxButtonTitle, WhatsAppOutboundMessage.MaxListRowTitle })
        {
            var index = Array.FindIndex(WhatsAppPersonTextBuilder.Titles(choices, length), title => Fold(title) == written);
            if (index >= 0) return choices[index];
        }
        var words = Words(text);
        return words.Trim().Length < 2 ? null
            : choices.Where(choice => Words(choice.Label).Contains(words, StringComparison.Ordinal)).Take(2).ToArray() is [var only] ? only : null;
    }

    // Con un espacio a cada lado, «no» no señala a «Norte».
    private static string Words(string value) => $" {IdentifierNormalizer.ToAsciiIdentifier(value, ' ')} ";

    private static string Fold(string value) => IdentifierNormalizer.FoldDiacritics(value, collapseWhitespace: true).Trim(' ', '.', ',', '¿', '?', '¡', '!');
}
