using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed partial class FormOfferFilterResolver
{
    /// <summary>Comprueba que la opción del origen pertenece a una cadena de selecciones ofrecibles al miembro.</summary>
    public async Task<bool> AllowsEntrySourceAsync(IReadOnlyList<FormDraftQuestion> questions, Guid fieldId, Guid optionId,
        StructuredRecipient respondent, CancellationToken ct)
    {
        var reads = new FormOfferFilterReads();
        // Los orígenes son anteriores en el borrador. Recorrerlo hacia atrás también acota una versión inválida.
        for (var index = questions.Count - 1; index >= 0; index--)
        {
            var question = questions[index];
            if (question.FieldId != fieldId) continue;
            if (question.CatalogId is not { } catalogId
                || await catalogs.FindAsync(catalogId, ct) is not { IsActive: true, Source: FormCatalogSource.Manual }
                || await catalogs.FindPresentationAsync(catalogId, ct) is not { } presentation
                || (await catalogs.ListItemsByIdsAsync(catalogId, [optionId], ct)).SingleOrDefault() is not { IsActive: true } option)
                return false;

            var values = FormCatalogItem.FieldValuesFromJson(option.FieldValuesJson);
            var answer = ReadEntrySourceAnswer(question, FilterFields(catalogId, presentation, reads), values);
            var resolved = await ResolveAsync(FormStructuredVersionBuilder.MapQuestion(question), catalogId,
                presentation, respondent, reads, ct, answer);
            if (resolved.ProblemCode is not null || !MatchesEntrySource(values, resolved.Match)) return false;
            if (question.DependsOnFieldId is not { } source) return true;
            if (answer is not { } nextOption) return false;
            (fieldId, optionId) = (source, nextOption);
        }

        return false;
    }

    private static Guid? ReadEntrySourceAnswer(FormDraftQuestion question, IReadOnlyDictionary<Guid, FormCatalogField> fields,
        IReadOnlyDictionary<string, JsonElement> values)
    {
        Guid? answer = null;
        foreach (var filter in question.RecipientFilters ?? [])
        {
            if (filter.Mode != FormRecipientFilterMode.Answer) continue;
            if (!fields.TryGetValue(filter.FieldId, out var field)
                || FormCatalogFieldValues.StoredOptionId(values, field.Key) is not { } optionId
                || (answer.HasValue && answer.Value != optionId)) return null;
            answer = optionId;
        }

        return answer;
    }

    internal static bool MatchesEntrySource(IReadOnlyDictionary<string, JsonElement> values, string? match) =>
        match is null || FormCatalogItem.FieldValuesFromJson(match).All(filter =>
            values.TryGetValue(filter.Key, out var actual) && FormCatalogFieldValues.SameValue(actual, filter.Value));
}
