using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static partial class WhatsAppFlowBuilder
{
    private static bool IsFileQuestion(StructuredFormQuestion question) =>
        StructuredAnswerRules.IsFileType(question.Type);

    private static List<int> PlanScreenStarts(IReadOnlyList<StructuredFormQuestion> questions)
    {
        // El selector abre pantalla a partir de su pregunta. Las siguientes preguntas comunes permanecen con él.
        var starts = new List<int> { 0 };
        for (var i = 1; i < questions.Count; i++)
        {
            if (IsFileQuestion(questions[i])) starts.Add(i);
        }
        return starts;
    }

    private static string ScreenId(int index) => index switch
    {
        0 => WhatsAppFlowLimits.ScreenId,
        <= 26 => $"{WhatsAppFlowLimits.ScreenId}_{(char)('A' + index - 1)}",
        _ => $"{WhatsAppFlowLimits.ScreenId}_{(char)('A' + (index - 27) / 26)}{(char)('A' + (index - 27) % 26)}",
    };

    private static void AddScreenTitles(JsonArray children, List<WhatsAppFlowChildTarget> childTargets,
        (StructuredSectionTitle Title, int Index)[] titles, int screenIndex)
    {
        foreach (var (title, index) in titles)
        {
            children.Add(new JsonObject { ["type"] = "TextSubheading", ["text"] = title.Text });
            childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Title, index, null, title.TitleId, screenIndex));
        }
    }

    private static WhatsAppFlowFieldEntry BuildFieldEntry(StructuredFormQuestion question, string key) => new(
        key, question.FieldId, question.Type, question.Required, question.MaxLength, question.Decimals, question.MinSelections,
        question.MaxSelections, question.CatalogId,
        question.CatalogId is null && question.Options.Count > 0
            ? question.Options.ToDictionary(opt => opt.ChoiceId.ToString("D"), opt => opt.Label, StringComparer.Ordinal)
            : null,
        HasCustomHelp: !string.IsNullOrWhiteSpace(question.Help), Label: question.Label,
        MinFiles: question.MinFiles, MaxFiles: question.MaxFiles);

    private static JsonObject BuildFooter(string submitLabel, JsonObject footerPayload, string dataPrefix, string? next) => new()
    {
        ["type"] = "Footer",
        ["label"] = next is null ? submitLabel : $"${{{dataPrefix}{ContinueDataKey}}}",
        ["on-click-action"] = next is null
            ? new JsonObject { ["name"] = "complete", ["payload"] = footerPayload }
            : new JsonObject
            {
                ["name"] = "navigate",
                ["next"] = new JsonObject { ["type"] = "screen", ["name"] = next },
                ["payload"] = new JsonObject(),
            },
    };

    private static JsonObject BuildScreen(string id, string title, JsonArray children, bool isLast)
    {
        var screen = new JsonObject { ["id"] = id, ["title"] = title };
        if (isLast) screen["terminal"] = true;
        screen["layout"] = new JsonObject
        {
            ["type"] = "SingleColumnLayout",
            ["children"] = new JsonArray(new JsonObject
            {
                ["type"] = "Form",
                ["name"] = "form",
                ["children"] = children,
            }),
        };
        return screen;
    }

    private static JsonObject BuildPicker(StructuredFormQuestion question, string key, string? help, int maxFileKiB)
    {
        var isPhoto = question.Type == StructuredQuestionType.Photo;
        var suffix = isPhoto ? "photos" : "documents";
        var picker = new JsonObject
        {
            ["type"] = isPhoto ? "PhotoPicker" : "DocumentPicker",
            ["name"] = key,
            ["label"] = question.Label,
            [$"min-uploaded-{suffix}"] = question.MinFiles,
            [$"max-uploaded-{suffix}"] = question.MaxFiles,
            ["max-file-size-kb"] = maxFileKiB,
        };
        if (help is not null) picker["description"] = help;
        if (isPhoto) picker["photo-source"] = question.PhotoSource == StructuredPhotoSource.CameraOnly ? "camera" : "camera_gallery";
        else picker["allowed-mime-types"] = new JsonArray(StructuredAnswerRules.DocumentMediaTypes.Select(static type => JsonValue.Create(type)).ToArray());
        return picker;
    }
}
