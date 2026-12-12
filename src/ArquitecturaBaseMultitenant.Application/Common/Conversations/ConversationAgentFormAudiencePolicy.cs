using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Common.Conversations;

internal static class ConversationAgentFormAudiencePolicy
{
    internal static bool Allows(ConversationCaseAudience audience, StructuredFormAudience form) =>
        form == StructuredFormAudience.Both || (audience, form) is
            (ConversationCaseAudience.Customers, StructuredFormAudience.Customers) or
            (ConversationCaseAudience.Internal, StructuredFormAudience.Employees);

    internal static async Task<bool> ChangedTargetsAreOfferedAsync(IConversationAgentFormReader? reader,
        IReadOnlyList<ConversationAgentCase> current, IReadOnlyList<ConversationAgentCase> previous, CancellationToken ct)
    {
        var before = previous.SelectMany(References).ToHashSet();
        var changed = current.SelectMany(References).Distinct().Where(reference => !before.Contains(reference)).ToArray();
        if (changed.Length == 0) return true;
        if (reader is null) return false;

        var rows = await reader.ListByIdsAsync([.. changed.Select(reference => reference.FormId).Distinct()], ct);
        var known = rows.ToDictionary(row => row.Id, row => row.Audience);
        return changed.All(reference => known.TryGetValue(reference.FormId, out var offered)
            && Allows(reference.Audience, offered));
    }

    private static IEnumerable<(Guid CaseId, ConversationCaseAudience Audience, Guid FormId)> References(ConversationAgentCase item)
    {
        if (item.Action.FormId is { } formId) yield return (item.Id, item.Audience, formId);
        foreach (var button in item.Action.Buttons ?? [])
            if (button.FormId is { } target) yield return (item.Id, item.Audience, target);
    }
}
