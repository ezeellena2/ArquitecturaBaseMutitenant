using System.Globalization;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static partial class WhatsAppFlowBuilder
{
    private static ConditionPlan PlanConditions(StructuredFormVersion version, LogicScreenPlan screens)
    {
        var questions = version.Questions;
        var plan = new ConditionPlan();
        var earlier = new Dictionary<Guid, int>();
        for (var index = 0; index < questions.Count; index++)
        {
            var question = questions[index];
            var predicates = new List<FlowPredicate>();
            plan.ByQuestion.Add(predicates);
            var conditions = question.VisibleIf ?? [];
            var previousIssues = plan.Issues.Count;
            for (var at = 0; at < conditions.Count; at++)
            {
                var condition = conditions[at];
                var reason = "chain";
                if (earlier.TryGetValue(condition.FieldId, out var source) && screens.Owners.ContainsKey(source))
                    reason = AddPredicate(questions, plan, index, at, source, condition, predicates);
                if (reason.Length > 0) plan.Issues.Add(ConditionIssue(question, index, at, reason));
            }

            if (conditions.Count > 0 && plan.Issues.Count == previousIssues
                && IsFileQuestion(question) && CannotSkipFile(questions, screens, index, predicates.Count))
                plan.Issues.Add(ConditionIssue(question, index, 0, "file"));
            earlier[question.FieldId] = index;
        }

        return plan;
    }

    private static string AddPredicate(IReadOnlyList<StructuredFormQuestion> questions, ConditionPlan plan, int index, int at,
        int source, StructuredFormCondition condition, List<FlowPredicate> predicates)
    {
        var controller = questions[source];
        var reason = UnsupportedCondition(controller, condition);
        if (reason is not null) return reason;
        if (!TryMakePredicate(questions[index], at, source, controller, condition, out var predicate)) return "chain";

        var combined = plan.ByQuestion[source].Concat(predicates).Append(predicate)
            .DistinctBy(item => item.Signature, StringComparer.Ordinal).ToArray();
        if (combined.Length > MaxConditionDepth) return "chain";
        predicates.Clear();
        predicates.AddRange(combined);
        if (predicate.Flag is not null) plan.Flags.Add(predicate);
        if (predicate.CatalogItemId is not null) plan.CatalogValues.Add(predicate);
        return string.Empty;
    }

    private static string? UnsupportedCondition(StructuredFormQuestion controller, StructuredFormCondition condition) =>
        controller.Type switch
        {
            StructuredQuestionType.Number => "number",
            StructuredQuestionType.Date when condition.Operator is "gte" or "lte" => "date",
            StructuredQuestionType.MultiChoice => "multiple",
            StructuredQuestionType.Photo or StructuredQuestionType.Document => "file",
            StructuredQuestionType.Email when condition.Operator == "equals" => "email",
            StructuredQuestionType.Choice when controller.CatalogId is not null && condition.Values.Count > 1 => "catalogValues",
            _ when condition.Operator == "unanswered" && controller.VisibleIf is { Count: > 0 } => "unansweredConditional",
            _ => null,
        };

    private static bool TryMakePredicate(StructuredFormQuestion dependent, int at, int source, StructuredFormQuestion controller,
        StructuredFormCondition condition, out FlowPredicate predicate)
    {
        var values = condition.Values.Select(value => NormalizePredicateValue(controller.Type, value)).ToArray();
        var signature = $"{FieldKey(controller.FieldId)}:{condition.Operator}:{string.Join(',', values.Order(StringComparer.Ordinal))}";
        var field = FieldKey(dependent.FieldId);
        var key = at == 0 ? field : $"{field}_{VersionWireFormatter.Format(at)}";
        predicate = new FlowPredicate(source, condition.Operator, signature);
        if (condition.Operator is "answered" or "unanswered") return values.Length == 0;
        if (values.Length == 0 || values.Any(value => value is null)) return false;
        if (controller.CatalogId is not null)
        {
            if (values.Length != 1 || condition.Operator != "in" || !Guid.TryParse(values[0], out var itemId)) return false;
            predicate = predicate with { CatalogItemId = itemId, CatalogValueKey = key + "_option" };
            return true;
        }

        if (condition.Operator == "in" && values.Length > 1)
        {
            predicate = predicate with { Flag = key + "_shown", MatchingOptions = values.OfType<string>().ToHashSet(StringComparer.Ordinal) };
            return controller.Type is StructuredQuestionType.YesNo or StructuredQuestionType.Choice;
        }

        predicate = predicate with { Literal = values[0] };
        return values.Length == 1 && (condition.Operator == "equals" && controller.Type == StructuredQuestionType.Date
            || condition.Operator == "in" && controller.Type is StructuredQuestionType.YesNo or StructuredQuestionType.Choice);
    }

    private static string? NormalizePredicateValue(StructuredQuestionType type, string value) => type switch
    {
        StructuredQuestionType.Date when DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _) => value,
        StructuredQuestionType.YesNo when value is "true" or "false" => value,
        StructuredQuestionType.Choice when Guid.TryParse(value, out var id) => id.ToString("D"),
        _ => null,
    };

    private static StructuredFormIssue ConditionIssue(StructuredFormQuestion question, int index, int at, string reason) =>
        new(question.FieldId, null, null, $"questions.{index}.visibleIf.{at}", WhatsAppErrors.FlowConditionNotSupportedCode, Reason: reason);

    private static string FlowExpression(FlowPredicate predicate, StructuredFormVersion version, LogicScreenPlan plan, int at)
    {
        if (predicate.Flag is not null) return $"${{data.{predicate.Flag}}}";
        var key = FieldKey(version.Questions[predicate.Source].FieldId);
        var reference = FlowFormReference(plan.Owners[predicate.Source], at, key);
        return predicate.Operator switch
        {
            "answered" => $"{reference} != ''",
            "unanswered" => $"{reference} == ''",
            _ when predicate.CatalogValueKey is { } valueKey => $"{reference} == ${{{SystemDataPrefix(at)}{valueKey}}}",
            _ => $"{reference} == '{predicate.Literal}'",
        };
    }

    private static string FlowFormReference(int owner, int screen, string key) =>
        owner == screen ? $"${{form.{key}}}" : $"${{screen.{ScreenId(owner)}.form.{key}}}";

    private static string SystemDataPrefix(int screen) => screen == 0 ? "data." : $"screen.{WhatsAppFlowLimits.ScreenId}.data.";

    private static JsonObject WrapByConditions(JsonObject control, IReadOnlyList<FlowPredicate> predicates,
        StructuredFormVersion form, LogicScreenPlan plan, int at) => predicates.Reverse().Aggregate(control,
        (child, predicate) => LogicIf(FlowExpression(predicate, form, plan, at), child));

    private static JsonObject LogicIf(string expression, JsonObject whenTrue, JsonObject? whenFalse = null)
    {
        var node = new JsonObject { ["type"] = "If", ["condition"] = expression, ["then"] = new JsonArray(whenTrue) };
        if (whenFalse is not null) node["else"] = new JsonArray(whenFalse);
        return node;
    }

    private static JsonObject FlagOption(string id, string title, IReadOnlyList<FlowPredicate> flags) =>
        new() { ["id"] = id, ["title"] = title, ["on-select-action"] = BuildFlagAction(id, flags) };

    private static JsonObject BuildFlagAction(string id, IReadOnlyList<FlowPredicate> flags) => new()
    {
        ["name"] = "update_data",
        ["payload"] = new JsonObject(flags.Select(flag => KeyValuePair.Create(flag.Flag!,
            (JsonNode?)JsonValue.Create(flag.MatchingOptions!.Contains(id))))),
    };

    private static JsonObject FlowFlagSchema() => new() { ["type"] = "boolean", ["__example__"] = false };

    private static void AddFlaggedOptions(JsonObject control, string key,
        JsonObject data, string dataPrefix, IReadOnlyList<FlowPredicate> flags)
    {
        if (flags.Count == 0) return;
        if (control["data-source"] is JsonArray options)
        {
            foreach (var option in options)
                option!["on-select-action"] = BuildFlagAction((string)option["id"]!, flags);
            return;
        }

        var source = key + "_options";
        var example = FlagYesNoOptions(flags, "es");
        EnsureOptionArrayDataSchema(data, source, includeDescription: false, example);
        data[source]!["items"]!["properties"]!["on-select-action"] = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["name"] = new JsonObject { ["type"] = "string" },
                ["payload"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject(flags.Select(flag => KeyValuePair.Create(flag.Flag!,
                        (JsonNode?)new JsonObject { ["type"] = "boolean" }))),
                },
            },
        };
        control["data-source"] = $"${{{dataPrefix}{source}}}";
    }

    private static JsonArray FlagYesNoOptions(IReadOnlyList<FlowPredicate> flags, string language) => new(
        FlagOption("true", WhatsAppTexts.Get("Flow.Yes", language), flags),
        FlagOption("false", WhatsAppTexts.Get("Flow.No", language), flags));

    private static void AddConditionRuntimeData(StructuredFormVersion form, ConditionPlan conditions, JsonObject data, string culture,
        IReadOnlyDictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>? catalogOptions)
    {
        foreach (var flag in conditions.Flags) data[flag.Flag!] = false;
        foreach (var group in conditions.Flags.GroupBy(flag => flag.Source))
        {
            var source = form.Questions[group.Key];
            if (source.Type == StructuredQuestionType.YesNo)
                data[FieldKey(source.FieldId) + "_options"] = FlagYesNoOptions(group.ToArray(), culture);
        }

        foreach (var value in conditions.CatalogValues)
        {
            var fieldId = form.Questions[value.Source].FieldId;
            var options = catalogOptions?.GetValueOrDefault(fieldId);
            data[value.CatalogValueKey!] = options?.FirstOrDefault(item => item.ItemId == value.CatalogItemId)?.Id ?? "-";
        }
    }

    private sealed record FlowPredicate(int Source, string Operator, string Signature, string? Literal = null,
        string? Flag = null, HashSet<string>? MatchingOptions = null, Guid? CatalogItemId = null, string? CatalogValueKey = null);

    private sealed class ConditionPlan
    {
        public List<List<FlowPredicate>> ByQuestion { get; } = [];
        public List<FlowPredicate> Flags { get; } = [];
        public List<FlowPredicate> CatalogValues { get; } = [];
        public List<StructuredFormIssue> Issues { get; } = [];
    }
}
