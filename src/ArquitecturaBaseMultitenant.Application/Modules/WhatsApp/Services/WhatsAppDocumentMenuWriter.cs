using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Resuelve un adjunto sin destino dentro del turno original, sin volver a iniciar el bot de bienvenida.</summary>
internal sealed class WhatsAppDocumentMenuWriter(IWhatsAppChatRepository chats, IWhatsAppAssistantActionRepository actions,
    WhatsAppDocumentMenuGuard guard, WhatsAppDocumentMenuIssuer issuer, Predicate<PrepareWhatsAppFormDocument> canOffer,
    TimeProvider clock)
{
    internal bool CanOffer(PrepareWhatsAppFormDocument message) => canOffer(message);

    internal async Task<Result> WriteAsync(StructuredIncomingDocument incoming, CancellationToken ct)
    {
        if (await chats.GetByIdForUpdateAsync(incoming.ConversationId, ct) is not
            { AttentionMode: WhatsAppAttentionMode.Assistant, AwaitingReply: true } chat ||
            await actions.HasAppliedTurnAsync(chat.Id, incoming.MessageId, ct) ||
            await guard.ReadInputAsync(chat, incoming, ct) is not { } input ||
            await guard.ReadAgentAsync(chat, ct) is not { } config) return Result.Success();

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (!chat.IsWindowOpen(nowUtc)) return Result.Success();
        if (RequestsPerson(input.Text) || ConversationCasePolicy.ActiveCases(config, incoming.Inbox, ConversationInputKind.Document)
            .Any(item => item.IsFallback == true && item.Action.Kind == ConversationActionKind.Handoff))
        {
            await issuer.HandoffAsync(chat, incoming, config, nowUtc, ct);
            return Result.Success();
        }

        var menu = new WhatsAppDocumentMenu(incoming.FileId, incoming.CompanyId, chat.TeamId, incoming.Sender,
            await guard.OptionsAsync(chat, ct));
        await issuer.OfferAsync(chat, incoming, config, menu, nowUtc, ct);
        return Result.Success();
    }

    internal async Task<bool> TryChooseAsync(WhatsAppChat chat, WhatsAppInboundChannel channel, StructuredRecipient sender,
        Guid actionId, int position, DateTime nowUtc, CancellationToken ct)
    {
        if (await actions.GetForUpdateAsync(chat.Id, actionId, ct) is not { } action) return false;
        if (WhatsAppAssistantActionDetails.Read(action.Details)?.DocumentMenu is not { } menu ||
            channel.CompanyId != menu.CompanyId || sender != menu.Sender || position >= menu.Options.Count ||
            action.DecidedAtUtc + WhatsAppChatBase.Window <= nowUtc || action.SelectedButtonPosition is not null ||
            await guard.FindSelectionAsync(chat, action, menu, menu.Options[position], ct) is not { } option) return true;

        if (option.TeamId is { } team)
        {
            if (action.TrySelectButton(position)) chat.RouteToTeam(team);
        }
        else await issuer.ReplyAsync(chat, action, menu, position, option.Reply!, nowUtc, ct);
        return true;
    }

    // El pie es un dato de la persona. Una mención, una negación o instrucciones dentro del archivo no autorizan un pase.
    private static bool RequestsPerson(string caption)
    {
        var start = 0;
        var closingQuote = '\0';
        for (var i = 0; i < caption.Length; i++)
        {
            var current = caption[i];
            if (closingQuote != '\0')
            {
                if (current == closingQuote)
                {
                    if (current == '\n') start = i + 1;
                    closingQuote = '\0';
                }
                continue;
            }

            closingQuote = current switch
            {
                '«' => '»',
                '“' => '”',
                '‘' => '’',
                '"' => '"',
                '\'' when i == 0 || !char.IsLetterOrDigit(caption[i - 1]) => '\'',
                '>' when caption.AsSpan(start, i - start).Trim().IsEmpty => '\n',
                _ => '\0',
            };
            if (current is not ('.' or '!' or '?' or '\n' or ';')) continue;
            if (IsPersonRequest(caption[start..i])) return true;
            start = i + 1;
        }
        return closingQuote == '\0' && IsPersonRequest(caption[start..]);
    }

    private static bool IsPersonRequest(string sentence)
    {
        var request = IdentifierNormalizer.FoldDiacritics(sentence, collapseWhitespace: true).Trim('¿', '¡', ' ');
        foreach (var courtesy in new[] { "por favor", "please" })
        {
            if (request.StartsWith(courtesy + ",", StringComparison.Ordinal) || request.StartsWith(courtesy + " ", StringComparison.Ordinal))
                request = request[courtesy.Length..].TrimStart(',', ' ', '¿');
            if (request.EndsWith(" " + courtesy, StringComparison.Ordinal))
                request = request[..^courtesy.Length].TrimEnd(' ', ',');
        }
        return request is "hablar con una persona" or "quiero hablar con una persona" or "necesito hablar con una persona"
            or "puedo hablar con una persona" or "pasame con una persona" or "quiero hablar con alguien"
            or "speak to a person" or "i want to speak to a person" or "can i talk to a person" or "talk to a person";
    }
}
