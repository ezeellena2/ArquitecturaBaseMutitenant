using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static partial class WhatsAppFlowBuilder
{
    internal const string DocumentPickerVisible = "sys_doc_picker";
    internal const string DocumentRetainedVisible = "sys_doc_retained";
    internal const string DocumentRetainedTitle = "sys_doc_title";
    internal const string DocumentRetainedName = "sys_doc_name";

    private static List<WhatsAppFlowChildTarget> DeclareRetainedDocument(
        JsonArray screens, IReadOnlyList<WhatsAppFlowChildTarget> targets, Guid fieldId)
    {
        var source = screens[0]!.AsObject();
        var data = source["data"]?.AsObject() ?? new JsonObject();
        data[DocumentPickerVisible] = new JsonObject { ["type"] = "boolean", ["__example__"] = true };
        data[DocumentRetainedVisible] = new JsonObject { ["type"] = "boolean", ["__example__"] = false };
        data[DocumentRetainedTitle] = new JsonObject { ["type"] = "string", ["__example__"] = "Adjuntamos tu documento" };
        data[DocumentRetainedName] = new JsonObject { ["type"] = "string", ["__example__"] = "Documento.pdf" };
        if (source["data"] is null) source.Insert(source.Count - 1, "data", data);

        var fieldKey = FieldKey(fieldId);
        var targetOffset = 0;
        for (var screenIndex = 0; screenIndex < screens.Count; screenIndex++)
        {
            var screen = screens[screenIndex]!.AsObject();
            var form = screen["layout"]?["children"]?.AsArray().OfType<JsonObject>()
                .FirstOrDefault(item => item["type"]?.GetValue<string>() == "Form");
            if (form?["children"] is not JsonArray controls) continue;

            for (var index = 0; index < controls.Count; index++)
            {
                if (controls[index] is not JsonObject picker || picker["name"]?.GetValue<string>() != fieldKey
                    || picker["type"]?.GetValue<string>() is not ("DocumentPicker" or "PhotoPicker")) continue;

                var prefix = screenIndex == 0 ? "data." : $"screen.{WhatsAppFlowLimits.ScreenId}.data.";
                picker["visible"] = Reference(prefix, DocumentPickerVisible);
                controls.Insert(index + 1, new JsonObject
                {
                    ["type"] = "If",
                    ["condition"] = Reference(prefix, DocumentRetainedVisible),
                    ["then"] = new JsonArray(
                        new JsonObject { ["type"] = "TextHeading", ["text"] = Reference(prefix, DocumentRetainedTitle) },
                        new JsonObject { ["type"] = "TextBody", ["text"] = Reference(prefix, DocumentRetainedName) }),
                });

                var map = targets.ToList();
                map.Insert(targetOffset + index + 1, targets[targetOffset + index]);
                return map;
            }

            targetOffset += controls.Count;
        }

        throw new InvalidOperationException("The attachment field of a sealed document version has no top-level media picker.");
    }

    private static string Reference(string prefix, string key) => "${" + prefix + key + "}";
}
