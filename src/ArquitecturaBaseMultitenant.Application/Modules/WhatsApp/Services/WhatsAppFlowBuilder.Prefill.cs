using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static partial class WhatsAppFlowBuilder
{
    public static StructuredFormCheck CheckPublishedProfile(StructuredFormVersion version)
    {
        var check = Check(version);
        if (!check.IsValid) return check;
        var size = BuildPublishedProfile(version).FlowJsonUtf8.Length;
        if (size <= WhatsAppFlowLimits.MaxFlowJsonBytes) return check;
        return check with
        {
            Issues = [new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowTooManyComponentsCode,
                WhatsAppFlowLimits.MaxFlowJsonBytes, size)],
        };
    }

    public static WhatsAppBuiltFlow BuildPublishedProfile(StructuredFormVersion version)
    {
        var legacy = Build(version);
        var planVersion = WithoutLocation(version);
        var hasLogic = HasFlowLogic(planVersion);
        var flagOwners = hasLogic
            ? PlanConditions(planVersion, PlanLogicScreens(planVersion.Questions)).Flags
                .Select(flag => planVersion.Questions[flag.Source].FieldId).ToHashSet()
            : [];
        var eligible = planVersion.Questions.Where(question => IsPrefillField(question) && !flagOwners.Contains(question.FieldId))
            .ToDictionary(question => FieldKey(question.FieldId), question => question.FieldId, StringComparer.Ordinal);
        var root = JsonNode.Parse(legacy.FlowJson)!.AsObject();
        var screens = root["screens"]!.AsArray();
        var declared = DeclarePrefill(screens, eligible);
        var profile = version.ReadsDocuments ? WhatsAppFlowLimits.DocumentProfile : WhatsAppFlowLimits.PrefillProfile;
        var retainedFieldId = version.ReadsDocuments ? version.DocumentAttachmentFieldId : null;
        var targets = retainedFieldId is { } fieldId ? DeclareRetainedDocument(screens, legacy.ChildTargets, fieldId) : legacy.ChildTargets;
        var fieldMap = JsonSerializer.Deserialize<WhatsAppFlowFieldMap>(legacy.FieldMapJson, CompactJson)! with
        {
            Profile = profile,
            PrefillScreens = declared.Count == 0 ? null : declared,
            ChildTargets = targets,
            HasLogic = hasLogic,
            RetainedDocumentFieldId = retainedFieldId,
        };
        var json = root.ToJsonString(CompactJson);
        var bytes = Encoding.UTF8.GetBytes(json);
        return legacy with
        {
            Profile = profile,
            ChildTargets = targets,
            FlowJson = json,
            FlowJsonUtf8 = bytes,
            FlowJsonHash = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            FieldMapJson = JsonSerializer.Serialize(fieldMap, CompactJson),
        };
    }

    private static Dictionary<string, IReadOnlyList<Guid>> DeclarePrefill(JsonArray screens, Dictionary<string, Guid> eligible)
    {
        var declared = new Dictionary<string, IReadOnlyList<Guid>>(StringComparer.Ordinal);
        var first = screens[0]!.AsObject();
        var data = first["data"]?.AsObject() ?? new JsonObject();

        foreach (var screen in screens.OfType<JsonObject>())
        {
            var id = screen["id"]!.GetValue<string>();
            var form = screen["layout"]?["children"]?.AsArray().OfType<JsonObject>()
                .FirstOrDefault(item => item["type"]?.GetValue<string>() == "Form");
            if (form?["children"] is not JsonArray controls) continue;
            var keys = controls.OfType<JsonObject>().Select(control => control["name"]?.GetValue<string>())
                .OfType<string>().Where(eligible.ContainsKey).Distinct(StringComparer.Ordinal).ToArray();
            if (keys.Length == 0) continue;
            var values = new JsonObject();
            foreach (var key in keys) values[key] = new JsonObject { ["type"] = "string" };
            var dataKey = WhatsAppFlowPrefillPolicy.DataKey(id);
            data[dataKey] = new JsonObject { ["type"] = "object", ["properties"] = values, ["__example__"] = new JsonObject() };
            form["init-values"] = id == WhatsAppFlowLimits.ScreenId ? "${data." + dataKey + "}" : "${screen.FORM.data." + dataKey + "}";
            declared.Add(id, [.. keys.Select(key => eligible[key])]);
        }
        if (data.Count > 0 && first["data"] is null) first.Insert(first.Count - 1, "data", data);
        return declared;
    }

    private static bool IsPrefillField(StructuredFormQuestion question) =>
        question.RowsOf is null && question.VisibleIf is not { Count: > 0 }
        && question.Type is StructuredQuestionType.ShortText or StructuredQuestionType.LongText or StructuredQuestionType.Number
            or StructuredQuestionType.Date or StructuredQuestionType.YesNo or StructuredQuestionType.Choice;
}
