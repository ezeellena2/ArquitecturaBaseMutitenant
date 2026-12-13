using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppDocumentCaseService(IWhatsAppChatRepository chats, IWhatsAppAssistantActionRepository actions,
    WhatsAppFormDocumentSource source, WhatsAppAgentResolver resolver, IConversationAgent agent, WhatsAppConversationTurnBuilder turns,
    WhatsAppAssistantTurnWriter writer, IUnitOfWork transactions, TimeProvider clock, ILogger<WhatsAppDocumentCaseService> logger)
    : IWhatsAppDocumentCaseService
{
    public Task<Result<bool>> TryApplyAsync(StructuredIncomingDocument incoming, CancellationToken ct) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppDocumentCase", async () =>
        {
            if (await actions.HasAppliedTurnAsync(incoming.ConversationId, incoming.MessageId, ct)) return true;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var chat = await chats.FindForAssistantTurnAsync(incoming.ConversationId, ct);
            if (chat is null || !CanApply(chat, incoming, nowUtc) ||
                await ReadConfigAsync(chat, incoming.Inbox, ct) is not { } config ||
                await source.FindLatestCaseInputAsync(incoming, ct) is not { } trigger ||
                await turns.BuildDocumentAsync(chat, trigger, incoming.Sender, config, nowUtc, ct) is not { } prepared)
                return false;

            if (SelectedCases(config, incoming.Inbox).All(item => !prepared.Menu.CaseIds.Contains(item.Id))) return false;
            var result = await agent.ProposeAsync(prepared.Turn, ct);
            if (result.IsFailure && result.Error.Code == ConversationAgentErrors.RetryableCode)
                throw new InvalidOperationException("The previous document case turn is still being processed.");
            if (result.IsFailure || SelectProposal(config, incoming.Inbox, prepared, result.Value) is not { } proposal)
                return false;
            return await ApplyAsync(incoming, prepared, proposal, config, ct);
        });

    private Task<Result<bool>> ApplyAsync(StructuredIncomingDocument incoming, WhatsAppPreparedConversationTurn prepared,
        ConversationProposal proposal, ConversationAgentConfig originalConfig, CancellationToken ct) =>
        transactions.ExecuteInTransactionAsync<Result<bool>>(async token =>
        {
            var chat = await chats.GetByIdForUpdateAsync(incoming.ConversationId, token);
            if (chat is null) return false;
            if (await actions.HasAppliedTurnAsync(chat.Id, incoming.MessageId, token)) return true;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (!CanApply(chat, incoming, nowUtc) ||
                await source.FindLatestCaseInputAsync(incoming, token) is not { } trigger ||
                trigger != prepared.Turn.Messages.SingleOrDefault(message => message.Id == incoming.MessageId) ||
                await ReadConfigAsync(chat, incoming.Inbox, token) is not { } config ||
                prepared.Turn.AgentId != config.Identity?.Id || originalConfig.Version != config.Version ||
                originalConfig.KnowledgeVersion != config.KnowledgeVersion ||
                SelectProposal(config, incoming.Inbox, prepared, proposal) is not { } active)
                return false;
            var saved = await writer.ApplyAsync(chat, prepared, active, config, nowUtc, token);
            return saved.IsFailure ? saved.Error : true;
        }, CommitPolicy.OnSuccess, ct);

    private async Task<ConversationAgentConfig?> ReadConfigAsync(WhatsAppChat chat, StructuredConversationInbox inbox, CancellationToken ct)
    {
        var config = await resolver.ReadStartedAsync(await resolver.ChooseAsync(chat, ct), ct);
        return config.IsSuccess && config.Value.Profile is not null && SelectedCases(config.Value, inbox).Length > 0 ? config.Value : null;
    }

    private static bool CanApply(WhatsAppChat chat, StructuredIncomingDocument expected, DateTime nowUtc) =>
        chat is { AttentionMode: WhatsAppAttentionMode.Assistant, AssistantTeamMenuOutboxId: null }
        && chat.ChannelId == expected.ChannelId && chat.IsWindowOpen(nowUtc);

    private static ConversationAgentCase[] SelectedCases(ConversationAgentConfig config, StructuredConversationInbox inbox) =>
        [.. ConversationCasePolicy.ActiveCases(config, inbox, ConversationInputKind.Document)
            .Where(item => item is { Input: ConversationInputKind.Document, IsFallback: not true })];

    internal static ConversationProposal? SelectProposal(ConversationAgentConfig config, StructuredConversationInbox inbox,
        WhatsAppPreparedConversationTurn prepared, ConversationProposal proposed)
    {
        var cases = SelectedCases(config, inbox).ToDictionary(item => item.Id);
        var selected = proposed.Actions.Where(action => action.CaseId is { } caseId && prepared.Menu.CaseIds.Contains(caseId) &&
            cases.TryGetValue(caseId, out var configured) && configured.Action.Kind == action.Kind).ToArray();
        return selected.Length == 0 ? null : new(selected);
    }
}
