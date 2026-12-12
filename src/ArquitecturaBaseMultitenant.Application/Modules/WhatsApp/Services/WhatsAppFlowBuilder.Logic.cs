using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static partial class WhatsAppFlowBuilder
{
    private const string AddRowDataKey = "sys_add_row";
    private const string AddAnotherRowDataKey = "sys_add_another_row";
    private const string ClosingDataKey = "sys_flow_closing";

    private static StructuredFormCheck CheckLogic(StructuredFormVersion version)
    {
        var questions = version.Questions;
        var issues = new List<StructuredFormIssue>();
        CheckFormLimits(version, questions.Count(question => question.Type != StructuredQuestionType.Rows), issues);
        CheckQuestionsAndTitles(version, issues);
        var plan = PlanLogicScreens(questions);
        var conditions = PlanConditions(version, plan);
        issues.AddRange(conditions.Issues);
        var warning = CheckRows(questions, plan.BlockIndex, issues);
        var hasFiles = CheckAttachments(version, issues);
        CheckLogicResponse(version, plan, hasFiles, issues);
        if (issues.Count > 0) return new StructuredFormCheck(issues, RowsWarning: warning);

        var built = BuildLogic(version, plan, conditions);
        if (built.ComponentCount > WhatsAppFlowLimits.MaxScreenComponents)
            issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowTooManyComponentsCode,
                WhatsAppFlowLimits.MaxScreenComponents, built.ComponentCount));
        if (built.Flow.FlowJsonUtf8.Length > WhatsAppFlowLimits.MaxFlowJsonBytes)
            issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowTooManyComponentsCode,
                WhatsAppFlowLimits.MaxFlowJsonBytes, built.Flow.FlowJsonUtf8.Length));
        return new StructuredFormCheck(issues, built.ComponentCount, warning);
    }

    private static StructuredFormRowsWarning? CheckRows(IReadOnlyList<StructuredFormQuestion> questions, int blockIndex,
        List<StructuredFormIssue> issues)
    {
        if (blockIndex < 0) return null;
        var block = questions[blockIndex];
        if (block.Rows is not { } rows)
        {
            issues.Add(new StructuredFormIssue(block.FieldId, null, null, $"questions.{blockIndex}.rows",
                WhatsAppErrors.FlowUnsupportedConfigurationCode));
            return null;
        }

        if (rows.MinRows > MaxFlowRows)
            issues.Add(new StructuredFormIssue(block.FieldId, null, null, $"questions.{blockIndex}.rows",
                WhatsAppErrors.FlowRowsMinimumOverLimitCode, MaxFlowRows, Minimum: rows.MinRows));
        var worstTitle = FormatRowTitle(block.Label, Math.Min(rows.MaxRows, MaxFlowRows), "es");
        if (worstTitle.Length > WhatsAppFlowLimits.SectionTitle)
            issues.Add(new StructuredFormIssue(block.FieldId, null, null, $"questions.{blockIndex}.label",
                WhatsAppErrors.FlowTextTooLongCode, WhatsAppFlowLimits.SectionTitle, worstTitle.Length));
        return rows.MaxRows > MaxFlowRows ? new StructuredFormRowsWarning(block.FieldId, MaxFlowRows, rows.MaxRows) : null;
    }

    private static void CheckLogicResponse(StructuredFormVersion version, LogicScreenPlan plan, bool hasFiles, List<StructuredFormIssue> issues)
    {
        var fields = BuildWireFields(version, plan);
        var questions = fields.Select(field => field.Question).ToArray();
        if (fields.Count > WhatsAppFlowLimits.MaxLogicResponseFields)
            issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowTooManyComponentsCode,
                WhatsAppFlowLimits.MaxLogicResponseFields, fields.Count));
        var limit = hasFiles || plan.BlockIndex >= 0 ? WhatsAppFlowLimits.MaxResponseBytesWithFiles : WhatsAppFlowLimits.MaxResponseBytes;
        var suffixBytes = fields.Sum(field => field.PayloadKey.Length - field.ControlKey.Length);
        if (EstimateWorstCaseResponseBytes(questions) + suffixBytes <= limit) return;
        var first = FindFirstTextQuestionIndex(version.Questions);
        issues.Add(new StructuredFormIssue(first < 0 ? null : version.Questions[first].FieldId, null, null,
            first < 0 ? "questions" : $"questions.{first}.maxLength", WhatsAppErrors.FlowResponseTooLargeCode));
    }

    private static LogicBuild BuildLogic(StructuredFormVersion version, LogicScreenPlan plan, ConditionPlan conditions)
    {
        var compiler = new LogicCompiler(version, plan, conditions);
        return compiler.Build();
    }

    private static JsonObject? BuildLogicRuntimeData(StructuredFormVersion version, JsonObject data, string culture,
        IReadOnlyDictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>? catalogOptions)
    {
        var plan = PlanLogicScreens(version.Questions);
        var conditions = PlanConditions(version, plan);
        AddConditionRuntimeData(version, conditions, data, culture, catalogOptions);
        if (plan.Screens.Any(screen => screen.AsksNext) && !data.ContainsKey(YesNoDataKey))
            data[YesNoDataKey] = BuildYesNoOptions(culture);
        foreach (var (key, value) in LogicText(version, plan, culture)) data[key] = value;
        return data.Count == 0 ? null : data;
    }

    private static IEnumerable<KeyValuePair<string, string>> LogicText(StructuredFormVersion version, LogicScreenPlan plan, string language)
    {
        if (plan.Screens.Count > 1) yield return KeyValuePair.Create(ContinueDataKey, WhatsAppTexts.Get("Flow.Continue", language));
        if (plan.Screens.Any(screen => screen.Closing))
        {
            yield return KeyValuePair.Create(ClosingDataKey, DisplayFormatter.FormatResource(WhatsAppTexts.Get("Flow.Closing", language),
                CultureInfo.GetCultureInfo(language), version.SubmitLabel));
        }

        if (plan.BlockIndex < 0) yield break;
        if (plan.Screens.Any(screen => screen.Row == 0)) yield return KeyValuePair.Create(AddRowDataKey, WhatsAppTexts.Get("Flow.AddRow", language));
        if (plan.Screens.Any(screen => screen.Row > 0 && screen.AsksNext))
            yield return KeyValuePair.Create(AddAnotherRowDataKey, WhatsAppTexts.Get("Flow.AddAnotherRow", language));
        foreach (var screen in plan.Screens.Where(screen => screen.Row > 0))
        {
            var row = screen.Row!.Value;
            yield return KeyValuePair.Create(RowTitleKey(row), FormatRowTitle(version.Questions[plan.BlockIndex].Label, row, language));
        }
    }

    private static string FormatRowTitle(string label, int row, string language) =>
        DisplayFormatter.FormatResource(WhatsAppTexts.Get("Flow.RowTitle", language), CultureInfo.GetCultureInfo(language), label, row);

    private static string RowTitleKey(int row) => $"sys_row_title_{VersionWireFormatter.Format(row)}";

    internal static string RowWireKey(string key, int row) => $"{key}_r{VersionWireFormatter.Format(row)}";

    internal static bool TryReadWireFieldKey(string key, out Guid fieldId, out int? row, int maximumRow = MaxFlowRows)
    {
        const int baseLength = 38;
        fieldId = Guid.Empty;
        row = null;
        if (key.Length < baseLength || !key.StartsWith("field_", StringComparison.Ordinal)
            || !Guid.TryParseExact(key.AsSpan(6, 32), "N", out fieldId) || fieldId == Guid.Empty) return false;
        if (key.Length == baseLength) return true;

        var suffix = key.AsSpan(baseLength);
        if (!suffix.StartsWith("_r", StringComparison.Ordinal)) return false;
        var ordinal = suffix[2..];
        if (ordinal.Length is 0 or > 2 || (ordinal.Length == 2 && ordinal[0] == '0')
            || !int.TryParse(ordinal, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 0 || value > maximumRow)
            return false;
        row = value;
        return true;
    }

    private sealed class LogicCompiler(StructuredFormVersion form, LogicScreenPlan plan, ConditionPlan conditions)
    {
        private readonly JsonObject systemData = [];
        private readonly JsonObject routing = [];
        private readonly List<WhatsAppFlowChildTarget> childTargets = [];
        private readonly int? maxFileBytes = form.Questions.Any(IsFileQuestion)
            ? form.MaxFileBytes ?? WhatsAppFlowLimits.MaxPickerFileBytes : null;
        private readonly IReadOnlyList<WireField> fields = BuildWireFields(form, plan);
        private readonly Dictionary<int, FlowTitle[]> titles = GroupTitles(form, plan);
        private int componentCount;

        public LogicBuild Build()
        {
            foreach (var (key, value) in LogicText(form, plan, "es")) EnsureStringDataSchema(systemData, key, value);
            foreach (var value in conditions.CatalogValues) EnsureStringDataSchema(systemData, value.CatalogValueKey!, "-");

            var screens = new JsonArray();
            for (var at = 0; at < plan.Screens.Count; at++) screens.Add(BuildLogicScreen(at));
            var first = screens[0]!.AsObject();
            if (first["data"] is JsonObject firstData)
            {
                foreach (var (key, value) in firstData) systemData[key] = value?.DeepClone();
                first.Remove("data");
            }
            if (systemData.Count > 0) first.Insert(first.Count - 1, "data", systemData);

            var root = new JsonObject { ["version"] = WhatsAppFlowLimits.FlowJsonVersion, ["routing_model"] = routing, ["screens"] = screens };
            var json = root.ToJsonString(CompactJson);
            var bytes = Encoding.UTF8.GetBytes(json);
            WhatsAppFlowRowsMap? rows = null;
            if (plan.BlockIndex >= 0)
            {
                var block = form.Questions[plan.BlockIndex];
                rows = new WhatsAppFlowRowsMap(block.FieldId, block.Rows!.MinRows, Math.Min(block.Rows.MaxRows, MaxFlowRows));
            }
            var entries = fields.Select(field => BuildFieldEntry(field.Question, field.PayloadKey) with
            {
                VisibleIf = field.Question.VisibleIf is { Count: > 0 } conditionsOfQuestion ? conditionsOfQuestion : null,
            }).ToArray();
            var profile = UsesEmailProfile(form) ? WhatsAppFlowLimits.EmailProfile : WhatsAppFlowLimits.LogicProfile;
            var map = JsonSerializer.Serialize(new WhatsAppFlowFieldMap(profile, entries, maxFileBytes, rows, childTargets), CompactJson);
            var flow = new WhatsAppBuiltFlow(profile, json, bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)), map, childTargets);
            return new LogicBuild(flow, componentCount);
        }

        private JsonObject BuildLogicScreen(int at)
        {
            var screen = plan.Screens[at];
            var terminal = at == plan.Screens.Count - 1;
            var children = new JsonArray();
            var routes = new JsonArray();
            routing.Add(ScreenId(at), routes);

            if (screen.Closing) AddSystemText(children, at, ClosingDataKey);
            if (screen.Row >= 0) AddBlockHeading(children, screen, at);
            foreach (var index in screen.Questions)
            {
                if (screen.Row is null) AddLogicTitles(children, index, at);
                AddQuestion(children, index, at);
            }

            if (screen.AsksNext) AddRowControl(children, at, screen.Row!.Value);
            if (!terminal && IsConditionalFileScreen(form.Questions, plan.Screens[at + 1]))
                AddLogicTitles(children, plan.Screens[at + 1].Questions[0], at, beforeConditionalFile: true);
            if (terminal) AddLogicTitles(children, form.Questions.Count, at);
            children.Add(LogicFooter(at, routes));
            childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Footer, 0, null, null, at));
            componentCount = Math.Max(componentCount, CountComponents(children));

            var result = BuildScreen(ScreenId(at), form.Name, children, terminal);
            if (conditions.Flags.Count > 0)
                result.Insert(result.Count - 1, "data", new JsonObject(conditions.Flags.Select(flag =>
                    KeyValuePair.Create(flag.Flag!, (JsonNode?)FlowFlagSchema()))));
            return result;
        }

        private void AddBlockHeading(JsonArray children, LogicScreen screen, int at)
        {
            if (screen.Row == 0 || screen.Row == 1 && form.Questions[plan.BlockIndex].Rows!.MinRows > 0)
                AddLogicTitles(children, plan.BlockIndex, at);
            if (screen.Row == 0) AddBlockName(children, at);
            if (screen.Row > 0) AddSystemText(children, at, RowTitleKey(screen.Row.Value), "TextSubheading");
        }

        // «¿Agregás un ítem?» abre el bloque, así que su pantalla lo nombra. Es texto fijo, no un dato: un Flow ya publicado
        // no declara un dato nuevo. Entra en un subtítulo, porque el chequeo frena el título más largo de sus ítems.
        private void AddBlockName(JsonArray children, int at)
        {
            var block = form.Questions[plan.BlockIndex];
            children.Add(new JsonObject { ["type"] = "TextSubheading", ["text"] = block.Label });
            childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Question, plan.BlockIndex, block.FieldId, null, at));
        }

        private void AddSystemText(JsonArray children, int at, string key, string type = "TextBody")
        {
            children.Add(new JsonObject { ["type"] = type, ["text"] = $"${{{SystemDataPrefix(at)}{key}}}" });
            childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Footer, 0, null, null, at));
        }

        private void AddLogicTitles(JsonArray children, int index, int at, bool beforeConditionalFile = false)
        {
            foreach (var title in titles.GetValueOrDefault(index) ?? [])
            {
                var first = title.Sections.FirstOrDefault(-1);
                var predicates = first < 0 ? [] : conditions.ByQuestion[first];
                var shared = predicates.Count > 0 && title.Sections.All(section => SameConditions(predicates, conditions.ByQuestion[section]));
                var startsWithFile = first >= 0 && IsFileQuestion(form.Questions[first]);
                var movesToPrevious = startsWithFile && !shared && predicates.Count > 0;
                if (movesToPrevious != beforeConditionalFile) continue;
                var control = new JsonObject { ["type"] = "TextSubheading", ["text"] = title.Value.Text };
                if (shared && !startsWithFile) control = WrapByConditions(control, predicates, form, plan, at);
                children.Add(control);
                childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Title, title.Index, null, title.Value.TitleId, at));
            }
        }

        private void AddQuestion(JsonArray children, int index, int at)
        {
            var question = form.Questions[index];
            var key = FieldKey(question.FieldId);
            var prefix = SystemDataPrefix(at);
            var control = BuildQuestionControl(question, key, systemData, prefix, maxFileBytes.GetValueOrDefault() / WhatsAppFlowLimits.BytesPerKiB);
            var flags = conditions.Flags.Where(flag => flag.Source == index).ToArray();
            AddFlaggedOptions(control, key, systemData, prefix, flags);
            if (!IsFileQuestion(question)) control = WrapByConditions(control, conditions.ByQuestion[index], form, plan, at);
            children.Add(control);
            childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Question, index, question.FieldId, null, at));
        }

        private void AddRowControl(JsonArray children, int at, int row)
        {
            var block = form.Questions[plan.BlockIndex];
            var key = FieldKey(block.FieldId);
            var prefix = SystemDataPrefix(at);
            var label = row == 0 ? AddRowDataKey : AddAnotherRowDataKey;
            var input = BuildQuestionControl(RowMarker(block), key, systemData, prefix, 0);
            input["label"] = $"${{{prefix}{label}}}";
            children.Add(input);
            childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Question, plan.BlockIndex, block.FieldId, null, at));
        }

        private JsonObject LogicFooter(int at, JsonArray routes)
        {
            if (at == plan.Screens.Count - 1)
            {
                var payload = new JsonObject(fields.Select(field => KeyValuePair.Create(field.PayloadKey,
                    (JsonNode?)JsonValue.Create(FlowFormReference(field.Screen, at, field.ControlKey)))));
                return BuildFooter(form.SubmitLabel, payload, SystemDataPrefix(at), next: null);
            }

            var screen = plan.Screens[at];
            var next = plan.Screens[at + 1];
            if (screen.AsksNext)
            {
                var key = FieldKey(form.Questions[plan.BlockIndex].FieldId);
                return LogicIf($"${{form.{key}}} == 'true'", Navigate(at, at + 1, routes), Navigate(at, AfterRows(plan), routes));
            }

            if (IsConditionalFileScreen(form.Questions, next))
            {
                var predicate = conditions.ByQuestion[next.Questions[0]][0];
                return LogicIf(FlowExpression(predicate, form, plan, at), Navigate(at, at + 1, routes), Navigate(at, at + 2, routes));
            }

            return Navigate(at, at + 1, routes);
        }

        private JsonObject Navigate(int from, int to, JsonArray routes)
        {
            var id = ScreenId(to);
            routes.Add(id);
            var footer = BuildFooter(form.SubmitLabel, [], SystemDataPrefix(from), id);
            var payload = footer["on-click-action"]!["payload"]!.AsObject();
            foreach (var flag in conditions.Flags) payload[flag.Flag!] = $"${{data.{flag.Flag}}}";
            return footer;
        }
    }

    private static bool SameConditions(IReadOnlyList<FlowPredicate> first, IReadOnlyList<FlowPredicate> second) =>
        first.Select(predicate => predicate.Signature).ToHashSet(StringComparer.Ordinal)
            .SetEquals(second.Select(predicate => predicate.Signature));

    private static int CountComponents(JsonArray children) =>
        children.Sum(child => 1 + (child?["then"] is JsonArray yes ? CountComponents(yes) : 0)
            + (child?["else"] is JsonArray no ? CountComponents(no) : 0));

    private static int AfterRows(LogicScreenPlan plan)
    {
        for (var at = plan.Screens.Count - 1; at >= 0; at--)
            if (plan.Screens[at].Row is not null) return at + 1;
        throw new InvalidOperationException("The flow has no row screens.");
    }

    private static StructuredFormQuestion RowMarker(StructuredFormQuestion block) =>
        block with { Type = StructuredQuestionType.YesNo, Required = true, Help = null };

    private static List<WireField> BuildWireFields(StructuredFormVersion form, LogicScreenPlan plan)
    {
        var fields = new List<WireField>();
        for (var at = 0; at < plan.Screens.Count; at++)
        {
            var screen = plan.Screens[at];
            foreach (var index in screen.Questions)
            {
                var question = form.Questions[index];
                var key = FieldKey(question.FieldId);
                fields.Add(new WireField(question, key, screen.Row is { } row ? RowWireKey(key, row) : key, at));
            }
            if (screen.AsksNext)
            {
                var block = form.Questions[plan.BlockIndex];
                var key = FieldKey(block.FieldId);
                fields.Add(new WireField(RowMarker(block), key, RowWireKey(key, screen.Row!.Value), at));
            }
        }
        return fields;
    }

    private static Dictionary<int, FlowTitle[]> GroupTitles(StructuredFormVersion form, LogicScreenPlan plan)
    {
        var topLevel = Enumerable.Range(0, form.Questions.Count).Where(i => form.Questions[i].RowsOf is null).ToArray();
        var groups = form.Titles.Select((title, index) =>
        {
            var next = index + 1 < form.Titles.Count ? form.Titles[index + 1].Start : topLevel.Length;
            var items = topLevel.Skip(title.Start).Take(next - title.Start)
                .Where(i => i == plan.BlockIndex || plan.Owners.ContainsKey(i)).ToArray();
            var position = topLevel.Skip(title.Start).FirstOrDefault(i => i == plan.BlockIndex || plan.Owners.ContainsKey(i), form.Questions.Count);
            return (position, new FlowTitle(title, index, items));
        });
        return groups.GroupBy(group => group.position).ToDictionary(group => group.Key, group => group.Select(item => item.Item2).ToArray());
    }

    private sealed record LogicBuild(WhatsAppBuiltFlow Flow, int ComponentCount);
    private sealed record WireField(StructuredFormQuestion Question, string ControlKey, string PayloadKey, int Screen);
    private sealed record FlowTitle(StructuredSectionTitle Value, int Index, IReadOnlyList<int> Sections);
}
