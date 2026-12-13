using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed record WhatsAppMessageActionLabel(string? Name, WhatsAppDocumentAction? DocumentAction, bool HideAction);

internal sealed class WhatsAppAssistantLabelResolver(IConversationAgentReader agents, IWhatsAppAssistantLabelReader messages,
    IFeatureService features, WhatsAppDocumentActionPolicy documents)
{
    internal async Task<string?> HistoricalAsync(Guid? agentId, CancellationToken ct) =>
        agentId is { } id ? (await agents.ReadIdentitiesAsync([id], ct)).SingleOrDefault()?.Name : await PrimaryAsync(ct);

    internal async Task<IReadOnlyDictionary<Guid, string>> CurrentAsync(IReadOnlyList<WhatsAppConversationRow> rows, CancellationToken ct)
    {
        var addressed = rows.Where(row => row.Inbox is not null && row.AttentionMode == WhatsAppAttentionMode.Assistant && !row.BotMenuPending).ToArray();
        if (addressed.Length == 0 || !await features.IsEnabledAsync("assistant", ct)) return new Dictionary<Guid, string>();

        var ids = addressed.Select(row => row.AssignedAssistantId).OfType<Guid>().Distinct().ToArray();
        var active = ids.Length == 0 ? new Dictionary<Guid, string>()
            : (await agents.ReadIdentitiesAsync(ids, ct)).Where(agent => agent.IsActive).ToDictionary(agent => agent.Id, agent => agent.Name);
        var fallback = addressed.Any(row => row.AssignedAssistantId is not { } id || !active.ContainsKey(id)) ? await PrimaryAsync(ct) : null;
        var labels = new Dictionary<Guid, string>(addressed.Length);
        foreach (var row in addressed)
            if ((row.AssignedAssistantId is { } id ? active.GetValueOrDefault(id) ?? fallback : fallback) is { } name)
                labels.Add(row.Id, name);
        return labels;
    }

    internal async Task<IReadOnlyDictionary<Guid, WhatsAppMessageActionLabel>> ForMessagesAsync(
        IReadOnlyList<WhatsAppChatMessageResponse> values, WhatsAppInbox? inbox, CancellationToken ct)
    {
        var ids = values.Select(value => value.AssistantActionId).OfType<Guid>().Distinct().ToArray();
        if (ids.Length == 0) return new Dictionary<Guid, WhatsAppMessageActionLabel>();
        var actions = await messages.ReadAsync(ids, ct);
        var owners = actions.Select(action => action.AgentId).OfType<Guid>().Distinct().ToArray();
        var names = owners.Length == 0 ? new Dictionary<Guid, string>()
            : (await agents.ReadIdentitiesAsync(owners, ct)).ToDictionary(agent => agent.Id, agent => agent.Name);
        var fallback = actions.Any(action => action.AgentId is null) ? await PrimaryAsync(ct) : null;
        var canReadDocuments = actions.Any(action => WhatsAppDocumentActionPolicy.Reason(action.Kind) is not null)
            && await documents.CanReadAsync(inbox, ct);
        var labels = new Dictionary<Guid, WhatsAppMessageActionLabel>(actions.Count);
        foreach (var action in actions)
        {
            var reason = WhatsAppDocumentActionPolicy.Reason(action.Kind);
            var tag = canReadDocuments && reason is { } allowed ? WhatsAppDocumentActionPolicy.Tag(allowed) : (WhatsAppDocumentAction?)null;
            var name = action.AgentId is { } owner ? names.GetValueOrDefault(owner) : fallback;
            labels.Add(action.ActionId, new(name, tag, reason is not null && !canReadDocuments));
        }
        return labels;
    }

    private async Task<string?> PrimaryAsync(CancellationToken ct)
    {
        var page = await agents.ListAsync(new ConversationAgentListRequest(), ct);
        return page.IsSuccess ? page.Value.Items.FirstOrDefault(agent => agent.IsPrimary)?.Name : null;
    }
}
