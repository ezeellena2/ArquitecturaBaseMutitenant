using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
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
        if (ConversationCasePolicy.RequestsPerson(input.Text) || ConversationCasePolicy.ActiveCases(config, incoming.Inbox, ConversationInputKind.Document)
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
}
