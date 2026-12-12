using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static class WhatsAppAgentActionRowsPolicy
{
    private const string ActionKey = WhatsAppAgentActionSource.ActionKey;
    internal sealed record RowChange(string Op, Guid Key,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Row);

    internal sealed record InboxChange(string Op, StructuredConversationInbox Key, JsonElement Row);

    internal static Result<AssistantActionResolvedValue> ResolveLimits(AssistantActionInput input, AssistantActionField field, bool exact)
    {
        var changes = new List<InboxChange>();
        foreach (var item in input.Value.EnumerateArray())
        {
            if (!AssistantActionInputs.TryReadRowOp(item, out var op, out var key, out var raw) || op != AssistantActionInputs.Change
                || raw is not { } row
                || WhatsAppConfigurationActionPolicy.Match<StructuredConversationInbox>(ActionKey, JsonSerializer.SerializeToElement(key), exact) is not { } inbox
                || changes.Any(change => change.Key == inbox.Item))
                return WhatsAppAgentActionSource.Invalid(input.Field);

            var normalized = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in row.EnumerateObject())
            {
                var itemField = field.ItemFields!.SingleOrDefault(itemField => itemField.Name == property.Name);
                if (itemField is null || property.Name == field.ItemKey || !itemField.Accepts(property.Value))
                    return WhatsAppAgentActionSource.Invalid(input.Field);
                var value = property.Name switch
                {
                    "reofferDeclined" => ReadChoice<WhatsAppAgentActionDraftPolicy.Reoffer>(property.Value, exact),
                    _ => property.Value,
                };
                if (value is null || !normalized.TryAdd(property.Name, value.Value))
                    return WhatsAppAgentActionSource.Invalid(input.Field);
            }
            if (normalized.Count == 0) return WhatsAppAgentActionSource.Invalid(input.Field);
            changes.Add(new(op, inbox.Item, JsonSerializer.SerializeToElement(normalized)));
        }

        return changes.Count == 0 ? WhatsAppAgentActionSource.Invalid(input.Field)
            : new AssistantActionResolvedValue(input.Field, input.Value, JsonSerializer.SerializeToElement(changes, InboxJson), null);
    }

    internal static readonly JsonSerializerOptions InboxJson = new(JsonSerializerOptions.Web)
    {
        Converters = { new JsonStringEnumConverter<StructuredConversationInbox>() },
    };

    internal static JsonElement? ReadActions(JsonElement written, bool exact)
    {
        var values = new List<AssistantActionOp<string>>();
        foreach (var raw in written.EnumerateArray())
        {
            if (!AssistantActionInputs.TryReadOp(raw, out var op, out var name)
                || WhatsAppConfigurationActionPolicy.Match<ConversationActionKind>(ActionKey, JsonSerializer.SerializeToElement(name), exact) is not { } found)
                return null;
            var id = found.Item.ToString();
            if (values.Any(value => value.Id == id)) return null;
            values.Add(new(op, id, found.Doubt));
        }
        return values.Count == 0 ? null : JsonSerializer.SerializeToElement(values, AssistantActionInputs.Json);
    }

    internal static async Task<Result<AssistantActionResolvedValue>> ResolveAsync(AssistantActionInput input, AssistantActionField field,
        ConversationAgentConfig current, bool exact, IConversationAgentFormReader? forms, CancellationToken ct)
    {
        var names = input.Field == WhatsAppAgentActionFields.Cases
            ? current.Cases.Where(item => item.IsFallback != true).Select(item => (item.Id, item.Name)).ToArray()
            : current.Knowledge?.Faq.Select(item => (item.Id, Name: item.Question)).ToArray() ?? [];
        var changes = new List<RowChange>();
        foreach (var item in input.Value.EnumerateArray())
        {
            if (!AssistantActionInputs.TryReadRowOp(item, out var op, out var key, out var raw))
                return WhatsAppAgentActionSource.Invalid(input.Field);
            var id = op == AssistantActionInputs.Add ? Guid.NewGuid() : Match(names, key!, exact);
            if (id == Guid.Empty || changes.Any(change => change.Key == id))
                return WhatsAppAgentActionSource.Invalid(input.Field);

            JsonElement? normalized = null;
            if (raw is { } row)
            {
                var typed = await ResolveRowAsync(row, field, exact, forms, ct);
                if (typed.IsFailure) return typed.Error;
                normalized = typed.Value;
            }
            changes.Add(new(op, id, normalized));
        }
        return changes.Count == 0 ? WhatsAppAgentActionSource.Invalid(input.Field)
            : new AssistantActionResolvedValue(input.Field, input.Value, JsonSerializer.SerializeToElement(changes, JsonSerializerOptions.Web), null);
    }

    internal static RowChange[] Read(AssistantActionResolvedValue? value) =>
        value?.Resolved is { ValueKind: JsonValueKind.Array } rows ? rows.Deserialize<RowChange[]>(JsonSerializerOptions.Web) ?? [] : [];

    private static Guid Match((Guid Id, string Name)[] candidates, string key, bool exact)
    {
        if (Guid.TryParse(key, out var id) && candidates.Any(row => row.Id == id)) return id;
        if (exact) return Guid.Empty;
        var found = candidates.Where(row => AssistantActionInputs.Same(row.Name, key)).Take(2).ToArray();
        return found.Length == 1 ? found[0].Id : Guid.Empty;
    }

    private static async Task<Result<JsonElement>> ResolveRowAsync(JsonElement row, AssistantActionField collection,
        bool exact, IConversationAgentFormReader? forms, CancellationToken ct)
    {
        var normalized = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in row.EnumerateObject())
        {
            var field = collection.ItemFields!.SingleOrDefault(item => item.Name == property.Name);
            if (field is null || !field.Accepts(property.Value)) return WhatsAppAgentActionSource.Invalid(collection.Name);
            var value = property.Name switch
            {
                "action" => ReadChoice<ConversationActionKind>(property.Value, exact),
                "input" => ReadChoice<ConversationInputKind>(property.Value, exact),
                "audience" => ReadChoice<ConversationCaseAudience>(property.Value, exact),
                WhatsAppAgentActionFields.Form => await ResolveFormAsync(property.Value, forms, ct),
                _ => property.Value,
            };
            if (value is null || !normalized.TryAdd(property.Name, value.Value))
                return WhatsAppAgentActionSource.Invalid(collection.Name);
        }
        return JsonSerializer.SerializeToElement(normalized);
    }

    internal static Guid? ReadFormId(JsonElement? row) =>
        row is { } value && value.TryGetProperty(WhatsAppAgentActionFields.Form, out var form)
            ? AssistantActionInputs.IdOf(form) : null;

    internal sealed record FormPage : PagedRequest;

    private static async Task<JsonElement?> ResolveFormAsync(JsonElement value, IConversationAgentFormReader? forms, CancellationToken ct)
    {
        if (forms is null || !AssistantActionInputs.IsWritten(value.GetString())) return null;
        if (AssistantActionInputs.IdOf(value) is { } id)
            return (await forms.ListByIdsAsync([id], ct)).Count == 1 ? JsonSerializer.SerializeToElement(id) : null;

        var written = value.GetString()!;
        var candidates = await forms.ListAsync(new FormPage { PageSize = PagedRequest.MaxPageSize, Search = AssistantActionInputs.SearchOf(written) }, null, ct);
        return candidates.TotalCount <= candidates.Items.Count
            && AssistantActionInputs.Match(candidates.Items, option => [option.Name], written, requireExact: true) is { } match
            ? JsonSerializer.SerializeToElement(match.Item.Id) : null;
    }

    private static JsonElement? ReadChoice<T>(JsonElement value, bool exact) where T : struct, Enum =>
        WhatsAppConfigurationActionPolicy.Match<T>(ActionKey, value, exact) is { } match
            ? JsonSerializer.SerializeToElement(match.Item.ToString()) : null;
}
