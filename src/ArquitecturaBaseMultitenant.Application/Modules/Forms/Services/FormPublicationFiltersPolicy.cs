using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Lo que deciden los filtros por destinatario de una pregunta al publicar (E16, B10): el problema que frena (<see cref="Issue"/> con
/// su <see cref="Error"/>) o, si no hay, el <see cref="Match"/> de los fijos para leer las opciones, si tiene filtros según quien lo
/// recibe (<see cref="ByRecipient"/>) y los avisos, que no frenan.
/// </summary>
internal sealed record FormPublicationFilterCheck(FormPublicationIssueResponse? Issue, Error? Error, bool IsFiltered, string? Match,
    bool ByRecipient, IReadOnlyList<FormPublicationWarningResponse> Warnings)
{
    public static FormPublicationFilterCheck Unfiltered { get; } = new(null, null, false, null, false, []);

    public static FormPublicationFilterCheck Blocked(FormPublicationIssueResponse issue, Error error) =>
        new(issue, error, true, null, false, []);

    public override string ToString() => nameof(FormPublicationFilterCheck);
}

/// <summary>
/// Decide sin escribir sobre los filtros por destinatario de una pregunta «De un catálogo» a mano al publicar (E16, B10, 37 y 157):
/// <list type="bullet">
/// <item>frenan un filtro según quien lo recibe en un formulario solo para clientes, un filtro que dejó de funcionar (con los criterios
/// de <see cref="FormOfferFilterResolver"/>) y, sin filtros según quien lo recibe, unos fijos que dejan más opciones que el tope de
/// WhatsApp (<c>CatalogTooLarge</c> con las que dejan, precisión 5);</item>
/// <item>avisan el máximo de opciones por combinación de datos, solo si pasa el tope o da cero; cuántas personas activas con
/// <c>formrecords.create</c> no tienen cada dato; y que a un cliente no se le va a poder mandar, en un formulario para los dos.</item>
/// </list>
/// Las cuentas son las de <c>offer-maximums</c> (B9, precisión 7), en SQL y sin traer opciones: con un filtro según quien lo recibe, un
/// catálogo de más de 200 opciones se publica.
/// </summary>
internal sealed class FormPublicationFiltersPolicy(FormOfferFilterResolver resolver, IFormPersonDataReader personData)
{
    public async Task<FormPublicationFilterCheck> CheckAsync(int index, FormDraftQuestion question, FormAudience audience,
        FormCatalogStoredRow catalog, FormCatalogPresentationRow presentation, FormOfferFilterReads reads, CancellationToken ct,
        bool appOnly = false)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(catalog);
        if (question.RecipientFilters is not { Count: > 0 } filters) return FormPublicationFilterCheck.Unfiltered;

        var byRecipient = filters.Any(filter => filter.Mode == FormRecipientFilterMode.Recipient);
        if (byRecipient && audience == FormAudience.Customers)
        {
            return FormPublicationFilterCheck.Blocked(Issue(question, $"questions.{index}", FormDraftErrors.RecipientFilterForCustomersCode),
                FormDraftErrors.RecipientFilterForCustomers(index));
        }

        var checkedFilters = await resolver.CheckForPublicationAsync(
            [.. filters.Select(filter => new StructuredOptionFilter(filter.FieldId, filter.PersonDataId, filter.Value, filter.SourceFieldId))],
            catalog.Id, presentation, reads, ct);
        if (checkedFilters.BrokenIndex is { } broken)
        {
            return FormPublicationFilterCheck.Blocked(
                Issue(question, $"questions.{index}.recipientFilters.{broken}", FormDraftErrors.RecipientFilterInvalidCode),
                FormDraftErrors.RecipientFilterInvalid(index, broken));
        }

        if (filters.Any(filter => filter.Mode == FormRecipientFilterMode.Answer))
            return new FormPublicationFilterCheck(null, null, true, checkedFilters.Match, true, []);

        var limit = question.Type == FormQuestionType.MultiChoice ? FormLimits.MaxMultiChoiceOptions : FormLimits.MaxCatalogChoiceOptions;
        var count = await personData.CountOfferOptionsAsync(new FormOfferOptionCountQuery(catalog.Id, checkedFilters.Match,
            [.. checkedFilters.Recipients.Select(recipient => recipient.Field)]), ct);
        if (!appOnly && checkedFilters.Recipients.Count == 0 && count.Max > limit)
        {
            return FormPublicationFilterCheck.Blocked(new FormPublicationIssueResponse(question.FieldId, null, null,
                $"questions.{index}.catalogId", FormDraftErrors.CatalogTooLargeCode, limit, count.Max, WhatsApp: true),
                FormDraftErrors.CatalogTooLarge(index));
        }

        return new FormPublicationFilterCheck(null, null, true, checkedFilters.Match, checkedFilters.Recipients.Count > 0,
            Warnings(question, audience, checkedFilters, count, limit, appOnly));
    }

    /// <summary>Los avisos de la pregunta, en el orden de la spec: el máximo o el cero, las personas sin el dato y los clientes.</summary>
    private static List<FormPublicationWarningResponse> Warnings(FormDraftQuestion question, FormAudience audience,
        FormOfferFilterCheck checkedFilters, FormOfferOptionCounts count, int limit, bool appOnly)
    {
        var warnings = new List<FormPublicationWarningResponse>();
        var label = checkedFilters.Recipients.Count == 0 ? null : count.MaxLabel;
        if (!appOnly && count.Max > limit)
        {
            warnings.Add(new FormPublicationWarningResponse(question.FieldId, FormPublicationWarningCode.MaxOptionsPerRecipient, count.Max,
                label, limit, null, null));
        }
        else if (count.Max == 0)
        {
            warnings.Add(new FormPublicationWarningResponse(question.FieldId, FormPublicationWarningCode.NoOptionsForRecipients, 0, null,
                limit, null, null));
        }

        foreach (var data in checkedFilters.Recipients.Select(recipient => recipient.Data).DistinctBy(data => data.Id))
        {
            if (count.PeopleWithoutData.GetValueOrDefault(data.Id) is var people and > 0)
            {
                warnings.Add(new FormPublicationWarningResponse(question.FieldId, FormPublicationWarningCode.PeopleWithoutData, null, null,
                    null, people, data.Name));
            }
        }

        if (!appOnly && checkedFilters.Recipients.Count > 0 && audience == FormAudience.Both)
        {
            warnings.Add(new FormPublicationWarningResponse(question.FieldId, FormPublicationWarningCode.NotForCustomers, null, null, null,
                null, null));
        }

        return warnings;
    }

    private static FormPublicationIssueResponse Issue(FormDraftQuestion question, string path, string code) =>
        new(question.FieldId, null, null, path, code, null, null);
}
