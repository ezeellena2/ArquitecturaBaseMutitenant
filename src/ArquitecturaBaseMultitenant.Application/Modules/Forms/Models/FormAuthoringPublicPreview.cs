using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Adapta el formulario sellado al contrato HTTP. El historial que recibe el modelo conserva su formato propio.</summary>
internal static class FormAuthoringPublicPreview
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    internal static JsonElement? Project(JsonElement content, IReadOnlyDictionary<Guid, string>? names,
        JsonElement? example, bool canReadTemplates)
    {
        if (FormAuthoringJson.Read<FormAuthoringFormContent>(content) is not { Questions: not null } form) return null;
        var questions = form.Questions.Select(question => question with
        {
            CatalogName = question.CatalogId is { } id ? names?.GetValueOrDefault(id) : null,
        }).ToArray();
        var shown = example is { } value ? FormAuthoringJson.Read<FormAuthoringExamplePreview>(value) : null;
        return JsonSerializer.SerializeToElement(form with
        {
            Questions = questions,
            Samples = shown?.Samples ?? form.Samples,
            SimilarTemplate = canReadTemplates ? shown?.SimilarTemplate : null,
        }, Options);
    }
}
