using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>La propuesta de cada mensaje, con su estado y permisos del momento antes de repetirla en el chat o enviarla al modelo.</summary>
internal sealed class AssistantProposalHistoryBuilder(IAssistantProposalRepository proposals, IStructuredAuthoring authoring)
{
    internal Task<bool> ExistsForMessageAsync(Guid conversationId, Guid messageId, CancellationToken ct) =>
        proposals.ExistsForMessageAsync(conversationId, messageId, ct);

    internal async Task<AssistantMessageProposalResponse?> CurrentAsync(Guid owner, Access access, Guid id, CancellationToken ct)
    {
        var row = await proposals.FindAsync(owner, access, id, ct);
        if (row is null) return null;
        var projected = Project(row);
        if (projected.AuthoringCheck() is not { } check) return projected;
        var visibility = await authoring.InspectAsync([check], ct);
        return visibility.Count == 1 ? projected.Present(visibility[0]) : null;
    }

    internal async Task<IReadOnlyDictionary<Guid, string>> HistoryAsync(Guid owner, Access access, Guid conversationId,
        IReadOnlyList<Guid> messageIds, CancellationToken ct)
    {
        if (access == Access.Platform) return new Dictionary<Guid, string>();
        var rows = await proposals.ListByMessagesAsync(owner, access, conversationId, messageIds, ct);
        var checks = rows.Where(row => row.Content is not null).Select(Project)
            .Select(row => row.AuthoringCheck()).OfType<StructuredAuthoringStateCheck>().ToArray();
        var visibility = (await authoring.InspectAsync(checks, ct)).ToDictionary(row => row.ProposalId);
        var data = new Dictionary<Guid, string>();
        foreach (var row in rows)
        {
            if (row.Content is not null)
            {
                if (visibility.TryGetValue(row.Id, out var available) && available.Unavailable is null)
                {
                    var shown = Project(row).Present(available);
                    data.Add(row.MessageId, AssistantProviderJson.Serialize(new { kind = shown.Kind, state = shown.State, content = shown.Content }));
                }
                continue;
            }
            var stored = AssistantTurnJson.Restore<AssistantProposalValues>(row.Values);
            data.Add(row.MessageId, new AssistantProposalHistory(row.ActionKey, stored.Target,
                stored.Values.Select(value => new AssistantProposalHistoryValue(value.Field, value.Written)).ToArray()).Render());
        }
        return data;
    }

    private static AssistantMessageProposalResponse Project(AssistantProposal row) =>
        AssistantMessageProposalResponse.From(row.Id, row.Kind, row.ActionId, row.ActionVersion, row.Content, row.State);
}
