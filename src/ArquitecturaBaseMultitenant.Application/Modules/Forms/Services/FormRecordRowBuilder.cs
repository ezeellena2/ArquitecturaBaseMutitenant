using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma las filas de la planilla con el esquema fijo del pedido (E15, B4 y precisiones 5 y 6): el número visible, la versión, quién
/// cargó y sus empresas con nombre (un pedido de cada uno por página) y los valores de las preguntas de la versión de cada respuesta.
/// En <c>values</c>, una pregunta ausente no existía en esa versión y <c>null</c> es «Sin respuesta». El nombre de un cliente llega
/// por <c>IStructuredContactSource</c> (B5).
/// </summary>
internal sealed class FormRecordRowBuilder(IUserDisplayNameReader userNames, IMemberDirectoryReader members)
{
    public async Task<PagedResult<FormRecordRowResponse>> BuildAsync(FormRecordSchema schema, FormRecordPageResponse page,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(page);
        var rows = page.Page.Items;
        if (rows.Count == 0) return page.Page.WithItems<FormRecordRowResponse>([]);

        var userIds = rows.Select(row => row.RespondentUserId).OfType<Guid>().Distinct().ToArray();
        var companyIds = rows.SelectMany(row => row.CompanyIds).Distinct().ToArray();
        var names = userIds.Length == 0 ? new Dictionary<Guid, string>() : await userNames.FindAsync(userIds, ct);
        var companies = companyIds.Length == 0
            ? new Dictionary<Guid, string>()
            : (await members.ListCompaniesByIdAsync(companyIds, ct)).ToDictionary(company => company.Id, company => company.Name);
        var valuesByRecord = page.Values.ToLookup(value => value.RecordId);

        return page.Page.Map(row => new FormRecordRowResponse(
            row.Id,
            FormRecord.FormatDisplayNumber(schema.Response.Prefix, row.Number),
            schema.VersionsById[row.VersionId].Number,
            row.SubmittedAtUtc,
            row.Channel,
            Respondent(row, names),
            [.. row.CompanyIds.Where(companies.ContainsKey).Select(id => new FormRecordCompanyResponse(id, companies[id]))],
            BuildValues(schema, row.VersionId, valuesByRecord[row.Id])));
    }

    /// <summary>
    /// Los valores de una respuesta en la forma de su versión: cada pregunta de esa versión con su valor, o <c>null</c> si quedó sin
    /// responder; «elegir varias» en el orden elegido, con los datos sellados de cada opción.
    /// </summary>
    public static IReadOnlyDictionary<Guid, FormRecordValueResponse?> BuildValues(FormRecordSchema schema, Guid versionId,
        IEnumerable<FormRecordValueRow> values)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(values);
        var byField = values.GroupBy(value => value.FieldId)
            .ToDictionary(group => group.Key, group => group.OrderBy(value => value.Position).ToArray());
        var result = new Dictionary<Guid, FormRecordValueResponse?>();
        foreach (var fieldId in schema.VersionsById[versionId].Questions.Select(question => question.FieldId))
        {
            result[fieldId] = byField.TryGetValue(fieldId, out var rows) ? ToValue(schema, rows) : null;
        }

        return result;
    }

    private static FormRecordRespondentResponse Respondent(FormRecordPageRow row, IReadOnlyDictionary<Guid, string> names) =>
        row.RespondentKind == FormRespondentKind.Member
            ? new FormRecordRespondentResponse(row.RespondentKind, row.RespondentUserId,
                row.RespondentUserId is { } userId ? names.GetValueOrDefault(userId) : null)
            : new FormRecordRespondentResponse(row.RespondentKind, row.RespondentContactId, Name: null);

    private static FormRecordValueResponse? ToValue(FormRecordSchema schema, FormRecordValueRow[] rows)
    {
        var first = rows[0];
        return first.Type switch
        {
            FormQuestionType.ShortText or FormQuestionType.LongText when first.TextValue is { } text => new FormRecordTextValueResponse(text),
            FormQuestionType.Number when first.NumberValue is { } number => new FormRecordNumberValueResponse(FormCatalogValueText.Number(number)),
            FormQuestionType.Date when first.DateValue is { } date => new FormRecordDateValueResponse(date),
            FormQuestionType.YesNo when first.BoolValue is { } boolean => new FormRecordBoolValueResponse(boolean),
            FormQuestionType.Choice or FormQuestionType.MultiChoice =>
                new FormRecordChoicesValueResponse([.. rows.Where(row => row.ChoiceId is not null).Select(row => ToChoice(schema, row))]),
            _ => null,
        };
    }

    private static FormRecordChoiceResponse ToChoice(FormRecordSchema schema, FormRecordValueRow row) => new(
        row.ChoiceId!.Value,
        row.ChoiceLabel ?? string.Empty,
        row.ChoiceCode,
        row.ChoiceDetail,
        row.ChoiceValue,
        row.CatalogId is { } catalogId && schema.CatalogsById.TryGetValue(catalogId, out var catalog) ? catalog.Name : null,
        [.. FormSealedChoiceField.ListFromJson(row.ChoiceFields).Select(field => new FormRecordChoiceFieldResponse(
            field.Key,
            field.Name,
            field.Type,
            field.Value,
            field.Type == FormCatalogFieldType.Catalog && field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString() : null))]);
}
