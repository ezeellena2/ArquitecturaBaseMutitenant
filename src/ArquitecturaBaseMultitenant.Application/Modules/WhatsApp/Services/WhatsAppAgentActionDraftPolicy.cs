using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static class WhatsAppAgentActionDraftPolicy
{
    internal enum Reoffer { Never, AfterDays }

    internal static Result<ConversationAgentConfig> Apply(ConversationAgentConfig current, IReadOnlyList<AssistantActionResolvedValue> values)
    {
        var fields = values.ToDictionary(value => value.Field, StringComparer.Ordinal);
        var cases = ApplyCases(current.Cases, WhatsAppAgentActionRowsPolicy.Read(fields.GetValueOrDefault(WhatsAppAgentActionFields.Cases)));
        if (cases.IsFailure) return cases.Error;
        var knowledge = ApplyKnowledge(current.Knowledge, fields);
        if (knowledge.IsFailure) return knowledge.Error;
        var changes = fields.GetValueOrDefault(WhatsAppAgentActionFields.Limits)?.Resolved;
        var rows = changes?.Deserialize<WhatsAppAgentActionRowsPolicy.InboxChange[]>(WhatsAppAgentActionRowsPolicy.InboxJson) ?? [];
        var customers = ApplyLimits(current.Limits.Customers, rows.SingleOrDefault(row => row.Key == StructuredConversationInbox.Customers)?.Row,
            fields.GetValueOrDefault(WhatsAppAgentActionFields.CustomersAllowedActions)?.Resolved);
        if (customers.IsFailure) return customers.Error;
        var internalInbox = ApplyLimits(current.Limits.Internal, rows.SingleOrDefault(row => row.Key == StructuredConversationInbox.Internal)?.Row,
            fields.GetValueOrDefault(WhatsAppAgentActionFields.InternalAllowedActions)?.Resolved);
        if (internalInbox.IsFailure) return internalInbox.Error;

        return current with
        {
            Profile = ApplyProfile(current.Profile, fields),
            Cases = cases.Value.Select((item, index) => item.IsFallback == true ? item : item with { Position = index }).ToArray(),
            Knowledge = knowledge.Value,
            Limits = new(customers.Value, internalInbox.Value),
        };
    }

    private static ConversationAgentProfile? ApplyProfile(ConversationAgentProfile? current, Dictionary<string, AssistantActionResolvedValue> fields)
    {
        if (!WhatsAppAgentActionFields.Profile.Any(field => fields.ContainsKey(field.Name))) return current;
        return new(Text(fields, "name") ?? current?.Name ?? string.Empty, Text(fields, "presentation") ?? current?.Presentation ?? string.Empty,
            Text(fields, "tone") ?? current?.Tone ?? string.Empty, Text(fields, "scope") ?? current?.Scope ?? string.Empty,
            Text(fields, "boundaries") ?? current?.Boundaries ?? string.Empty, Text(fields, "unknownResponse") ?? current?.UnknownResponse ?? string.Empty,
            Text(fields, "handoffMessage") ?? current?.HandoffMessage ?? string.Empty);
    }

    private static Result<ConversationAgentKnowledge?> ApplyKnowledge(ConversationAgentKnowledge? current, Dictionary<string, AssistantActionResolvedValue> fields)
    {
        if (!WhatsAppAgentActionFields.Knowledge.Any(field => fields.ContainsKey(field.Name))) return Result.Success(current);
        var rows = ApplyFaq(current?.Faq ?? [], WhatsAppAgentActionRowsPolicy.Read(fields.GetValueOrDefault(WhatsAppAgentActionFields.Faq)));
        if (rows.IsFailure) return rows.Error;
        var location = current?.Location;
        var kind = Choice<ConversationBusinessLocationKind>(fields, "locationKind") ?? location?.Kind ?? ConversationBusinessLocationKind.Unknown;
        if ((fields.ContainsKey("locationAddress") || fields.ContainsKey("locationReference")) && kind != ConversationBusinessLocationKind.Physical
            || fields.ContainsKey("locationArea") && kind != ConversationBusinessLocationKind.Area)
            return WhatsAppAgentActionSource.Invalid("locationKind");
        return new ConversationAgentKnowledge(
            new(Text(fields, "businessName") ?? current?.Business.Name ?? string.Empty,
                Text(fields, "businessDescription") ?? current?.Business.Description ?? string.Empty),
            new(kind,
                Text(fields, "locationAddress") ?? location?.Address, Text(fields, "locationReference") ?? location?.Reference,
                Text(fields, "locationArea") ?? location?.Area),
            current?.Hours ?? new([.. Enum.GetValues<DayOfWeek>().Select(_ =>
                new ConversationKnowledgeDay(ConversationBusinessDayState.Unknown, []))], []), Text(fields, "products") ?? current?.Products,
            Text(fields, "policies") ?? current?.Policies, rows.Value);
    }

    private static Result<ConversationAgentInboxLimits> ApplyLimits(ConversationAgentInboxLimits current, JsonElement? change, JsonElement? allowed)
    {
        if (change is not { } row)
            return allowed is null ? current : current with { AllowedActions = UpdatedActions(current, allowed.Value) };
        var reoffer = EnumFrom<Reoffer>(row, "reofferDeclined");
        var requestedDays = ReadNumber(row, "reofferDeclinedAfterDays");
        var days = requestedDays ?? current.ReofferDeclinedAfterDays;
        if (reoffer == Reoffer.AfterDays && days is null || reoffer == Reoffer.Never && requestedDays is not null)
            return WhatsAppAgentActionSource.Invalid("limits.reofferDeclinedAfterDays");

        return current with
        {
            MaxReplyLength = ReadNumber(row, "maxReplyLength") ?? current.MaxReplyLength,
            RepliesPerDay = ReadNumber(row, "repliesPerDay") ?? current.RepliesPerDay,
            FormOffersPerDay = ReadNumber(row, "formOffersPerDay") ?? current.FormOffersPerDay,
            ReofferDeclinedAfterDays = reoffer == Reoffer.Never ? null : days,
            RestrictedTopics = ReadText(row, "restrictedTopics") ?? current.RestrictedTopics,
            ForbiddenPromises = ReadText(row, "forbiddenPromises") ?? current.ForbiddenPromises,
            AllowedActions = allowed is { } actions ? UpdatedActions(current, actions) : current.AllowedActions,
        };
    }

    private static ConversationActionKind[] UpdatedActions(ConversationAgentInboxLimits current, JsonElement actions) =>
        AssistantActionInputs.Apply(current.AllowedActions ?? Enum.GetValues<ConversationActionKind>(),
            AssistantActionInputs.OpsOf<string>(actions)
                .Select(item => new AssistantActionOp<ConversationActionKind>(item.Op, Enum.Parse<ConversationActionKind>(item.Id), item.Doubt)))
            .Order().ToArray();

    private static Result<ConversationAgentCase[]> ApplyCases(IReadOnlyList<ConversationAgentCase> before,
        IReadOnlyList<WhatsAppAgentActionRowsPolicy.RowChange> changes) =>
        ApplyRows(before, changes, item => item.Id, ChangeCase, WhatsAppAgentActionFields.Cases);

    private static ConversationAgentCase ChangeCase(Guid id, ConversationAgentCase? before, JsonElement row)
    {
        var kind = EnumFrom<ConversationActionKind>(row, "action") ?? before?.Action.Kind ?? ConversationActionKind.Ignore;
        var text = ReadText(row, "text") ?? (kind == before?.Action.Kind ? before?.Action.Text : null);
        var formId = WhatsAppAgentActionRowsPolicy.ReadFormId(row);
        var action = new ConversationCaseAction(kind,
            formId ?? (kind == ConversationActionKind.OfferForm ? before?.Action.FormId : null), text,
            kind == ConversationActionKind.AskButtons ? before?.Action.Buttons : null);
        return new(id, ReadText(row, "name") ?? before?.Name ?? string.Empty, ReadText(row, "when") ?? before?.When ?? string.Empty,
            EnumFrom<ConversationCaseAudience>(row, "audience") ?? before?.Audience ?? ConversationCaseAudience.Both,
            EnumFrom<ConversationInputKind>(row, "input") ?? before?.Input ?? ConversationInputKind.Any,
            action, before?.Position ?? 0, row.TryGetProperty("active", out var active) ? active.GetBoolean() : before?.Active ?? true);
    }

    private static Result<ConversationKnowledgeFaq[]> ApplyFaq(IReadOnlyList<ConversationKnowledgeFaq> before,
        IReadOnlyList<WhatsAppAgentActionRowsPolicy.RowChange> changes) =>
        ApplyRows(before, changes, item => item.Id, (id, old, row) =>
            new(id, ReadText(row, "question") ?? old?.Question ?? string.Empty, ReadText(row, "answer") ?? old?.Answer ?? string.Empty),
            WhatsAppAgentActionFields.Faq);

    private static Result<T[]> ApplyRows<T>(IReadOnlyList<T> before, IReadOnlyList<WhatsAppAgentActionRowsPolicy.RowChange> changes,
        Func<T, Guid> id, Func<Guid, T?, JsonElement, T> change, string field) where T : class
    {
        var rows = before.ToList();
        foreach (var edit in changes)
        {
            var index = rows.FindIndex(row => id(row) == edit.Key);
            if (edit.Op == AssistantActionInputs.Add && index < 0 && edit.Row is { } added)
                rows.Add(change(edit.Key, null, added));
            else if (edit.Op == AssistantActionInputs.Change && index >= 0 && edit.Row is { } changed)
                rows[index] = change(edit.Key, rows[index], changed);
            else if (edit.Op == AssistantActionInputs.Remove && index >= 0)
                rows.RemoveAt(index);
            else
                return WhatsAppAgentActionSource.Invalid(field);
        }
        return rows.ToArray();
    }

    private static string? Text(Dictionary<string, AssistantActionResolvedValue> fields, string key) =>
        fields.GetValueOrDefault(key)?.Written.GetString();

    private static int? ReadNumber(JsonElement row, string key) => row.TryGetProperty(key, out var value) ? value.GetInt32() : null;

    private static T? Choice<T>(Dictionary<string, AssistantActionResolvedValue> fields, string key) where T : struct, Enum =>
        WhatsAppConfigurationActionPolicy.EnumOf<T>(fields.GetValueOrDefault(key)?.Resolved);

    private static string? ReadText(JsonElement row, string key) => row.TryGetProperty(key, out var value) ? value.GetString() : null;

    private static T? EnumFrom<T>(JsonElement row, string key) where T : struct, Enum =>
        row.TryGetProperty(key, out var value) ? WhatsAppConfigurationActionPolicy.EnumOf<T>(value) : null;
}
