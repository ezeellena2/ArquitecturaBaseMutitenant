using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAssistantLabelResolver(IConversationAgentReader agents, IWhatsAppAssistantLabelReader messages, IFeatureService features)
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

    internal async Task<IReadOnlyDictionary<Guid, string>> ForMessagesAsync(IReadOnlyList<WhatsAppChatMessageResponse> values, CancellationToken ct)
    {
        var ids = values.Select(value => value.AssistantActionId).OfType<Guid>().Distinct().ToArray();
        if (ids.Length == 0) return new Dictionary<Guid, string>();
        var actions = await messages.ReadAsync(ids, ct);
        var owners = actions.Select(action => action.AgentId).OfType<Guid>().Distinct().ToArray();
        var names = owners.Length == 0 ? new Dictionary<Guid, string>()
            : (await agents.ReadIdentitiesAsync(owners, ct)).ToDictionary(agent => agent.Id, agent => agent.Name);
        var fallback = actions.Any(action => action.AgentId is null) ? await PrimaryAsync(ct) : null;
        var labels = new Dictionary<Guid, string>(actions.Count);
        foreach (var action in actions)
            if ((action.AgentId is { } owner ? names.GetValueOrDefault(owner) : fallback) is { } name)
                labels.Add(action.ActionId, name);
        return labels;
    }

    private async Task<string?> PrimaryAsync(CancellationToken ct)
    {
        var page = await agents.ListAsync(new ConversationAgentListRequest(), ct);
        return page.IsSuccess ? page.Value.Items.FirstOrDefault(agent => agent.IsPrimary)?.Name : null;
    }
}
