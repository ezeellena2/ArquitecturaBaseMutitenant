using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma las filas de la planilla con el esquema fijo del pedido (E15, B4 y precisiones 5 y 6): el número visible, la versión, quién
/// cargó y sus empresas con nombre (un pedido de cada uno por página: los nombres, con <see cref="FormRecordRespondentResolver"/>, B5)
/// y los valores de las preguntas de la versión de cada respuesta. En <c>values</c>, una pregunta ausente no existía en esa versión y
/// <c>null</c> es «Sin respuesta». El Excel (B8) arma cada lote igual que una página.
/// </summary>
internal sealed class FormRecordRowBuilder(FormRecordRespondentResolver respondents, IMemberDirectoryReader members)
{
    public async Task<PagedResult<FormRecordRowResponse>> BuildAsync(FormRecordSchema schema, FormRecordPageResponse page,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(page);
        return page.Page.WithItems(await BuildManyAsync(schema, page.Page.Items, page.Values, page.Files, ct));
    }

    /// <summary>Las filas de esas respuestas, en su orden, con un pedido de nombres y uno de empresas para todas.</summary>
    public Task<IReadOnlyList<FormRecordRowResponse>> BuildManyAsync(FormRecordSchema schema, IReadOnlyList<FormRecordPageRow> rows,
        IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow> files, CancellationToken ct) =>
        BuildManyAsync(schema, rows, values, files, null, ct);

    /// <summary>Las filas con sus ítems hidratados cuando se recibió el lote de valores del bloque.</summary>
    public async Task<IReadOnlyList<FormRecordRowResponse>> BuildManyAsync(FormRecordSchema schema, IReadOnlyList<FormRecordPageRow> rows,
        IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow> files,
        IReadOnlyList<FormRecordRowValueRow>? itemValues, CancellationToken ct) =>
        [.. await StreamManyAsync(schema, rows, values, files, itemValues, ct)];

    /// <summary>
    /// Las mismas filas, armadas de a una a medida que se piden: el Excel las escribe y las suelta sin juntar el lote. Con
    /// <paramref name="itemValues"/> en <c>null</c> no se pidieron los ítems; una lista vacía dice que ninguno tiene valores.
    /// </summary>
    public async Task<IEnumerable<FormRecordRowResponse>> StreamManyAsync(FormRecordSchema schema, IReadOnlyList<FormRecordPageRow> rows,
        IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow> files,
        IReadOnlyList<FormRecordRowValueRow>? itemValues, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(files);
        if (rows.Count == 0) return [];

        var people = await PeopleAsync(rows, [], ct);
        var valuesByRecord = values.ToLookup(value => value.RecordId);
        var filesByRecord = files.ToLookup(file => file.RecordId);
        var itemsByRecord = itemValues?.ToLookup(item => item.Value.RecordId);
        return rows.Select(row => Row(schema, row, people, valuesByRecord[row.Id], filesByRecord[row.Id], itemsByRecord?[row.Id]));
    }

    /// <summary>
    /// La fila de una respuesta y los nombres de <paramref name="accountIds"/>, en el mismo pedido que el de quien cargó.
    /// </summary>
    public async Task<(FormRecordRowResponse Row, FormRecordRespondentNames Names)> BuildOneAsync(FormRecordSchema schema,
        FormRecordPageRow row, IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow> files, IReadOnlyList<Guid?> accountIds,
        IReadOnlyList<FormRecordRowValueRow> itemValues, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(files);
        var people = await PeopleAsync([row], accountIds, ct);
        return (Row(schema, row, people, values, files, itemValues), people.Names);
    }

    // Los nombres de quienes cargaron y de las cuentas de la actividad, en un solo pedido.
    private async Task<FormRecordPeople> PeopleAsync(IReadOnlyCollection<FormRecordPageRow> rows, IReadOnlyList<Guid?> accountIds,
        CancellationToken ct)
    {
        var companyIds = rows.SelectMany(row => row.CompanyIds).Distinct().ToArray();
        var named = rows.Select(row => (row.RespondentKind, row.RespondentId));
        var names = await respondents.FindNamesAsync(named.Concat(accountIds.Select(id => (FormRespondentKind.Member, id))), ct);
        var companies = companyIds.Length == 0
            ? new Dictionary<Guid, string>()
            : (await members.ListCompaniesByIdAsync(companyIds, ct)).ToDictionary(company => company.Id, company => company.Name);
        return new FormRecordPeople(names, companies);
    }

    private static FormRecordRowResponse Row(FormRecordSchema schema, FormRecordPageRow row, FormRecordPeople people,
        IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow> files,
        IEnumerable<FormRecordRowValueRow>? itemValues) => new(
        row.Id,
        FormRecord.FormatDisplayNumber(schema.Response.Prefix, row.Number),
        schema.VersionsById[row.VersionId].Number,
        row.SubmittedAtUtc,
        row.Channel,
        people.Names.Respondent(row.RespondentKind, row.RespondentId),
        [.. row.CompanyIds.Where(people.Companies.ContainsKey).Select(id => new FormRecordCompanyResponse(id, people.Companies[id]))],
        BuildValues(schema, row.VersionId, values, files, row.HiddenFieldIds, itemValues))
        {
            State = row.State,
            Corrected = row.Corrected,
            HasPdf = row.HasPdf,
            HasUnresolvedActions = row.HasUnresolvedActions,
        };

    /// <summary>
    /// Los valores de una respuesta en la forma de su versión: cada pregunta de esa versión con su valor, o <c>null</c> si quedó sin
    /// responder; «elegir varias» en el orden elegido, con los datos sellados de cada opción.
    /// </summary>
    public static IReadOnlyDictionary<Guid, FormRecordValueResponse?> BuildValues(FormRecordSchema schema, Guid versionId,
        IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow>? files = null,
        IReadOnlyCollection<Guid>? hiddenFieldIds = null, IEnumerable<FormRecordRowValueRow>? itemValues = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(values);
        var byField = values.GroupBy(value => value.FieldId)
            .ToDictionary(group => group.Key, group => group.OrderBy(value => value.Position).ToArray());
        var filesByField = (files ?? []).ToLookup(file => file.FieldId);
        var result = new Dictionary<Guid, FormRecordValueResponse?>();
        var questions = schema.VersionsById[versionId].Questions;
        var byBlock = itemValues?.ToLookup(value => value.BlockFieldId);
        foreach (var question in questions.Where(question => question.RowsOf is null))
        {
            var fieldId = question.FieldId;
            if (hiddenFieldIds?.Contains(fieldId) == true)
            {
                result[fieldId] = new FormRecordHiddenValueResponse();
            }
            else if (question.Type is FormQuestionType.Photo or FormQuestionType.Document)
            {
                result[fieldId] = filesByField.Contains(fieldId)
                    ? new FormRecordFilesValueResponse([.. filesByField[fieldId].OrderBy(file => file.Position).Select(file => file.ToResponse())])
                    : null;
            }
            else
            {
                result[fieldId] = !byField.TryGetValue(fieldId, out var rows) ? null
                    : question.Type == FormQuestionType.Rows && rows[0].NumberValue is { } count
                        ? BlockValue(schema, questions, fieldId, (int)count, byBlock?[fieldId])
                        : ToValue(schema, rows);
            }
        }

        return result;
    }

    private static FormRecordRowsValueResponse BlockValue(FormRecordSchema schema, IReadOnlyList<FormDraftQuestion> questions,
        Guid blockId, int count, IEnumerable<FormRecordRowValueRow>? itemValues)
    {
        if (itemValues is null) return new FormRecordRowsValueResponse(count);

        var children = questions.Where(question => question.RowsOf == blockId).ToArray();
        var values = itemValues.ToDictionary(item => (item.RowPosition, item.Value.FieldId), item => item.Value);
        var items = new FormRecordItemResponse[count];
        for (short position = 0; position < count; position++)
        {
            var row = new Dictionary<Guid, FormRecordValueResponse?>(children.Length);
            foreach (var child in children)
            {
                row[child.FieldId] = values.TryGetValue((position, child.FieldId), out var value) ? ToValue(schema, [value]) : null;
            }

            items[position] = new FormRecordItemResponse(position, row);
        }

        return new FormRecordRowsValueResponse(count, items);
    }

    private static FormRecordValueResponse? ToValue(FormRecordSchema schema, FormRecordValueRow[] rows)
    {
        var first = rows[0];
        return first.Type switch
        {
            FormQuestionType.ShortText or FormQuestionType.LongText when first.TextValue is { } text => new FormRecordTextValueResponse(text),
            FormQuestionType.Email when Email.Create(first.TextValue) is { IsSuccess: true } email =>
                new FormRecordTextValueResponse(DisplayFormatter.FormatEmail(email.Value)),
            FormQuestionType.Calculation when first.NumberValue is { } amount && first.Currency is { } currency =>
                new FormRecordMoneyValueResponse(new Money(amount, CurrencyCode.Create(currency).Value)),
            FormQuestionType.Number or FormQuestionType.Calculation when first.NumberValue is { } number =>
                new FormRecordNumberValueResponse(FormCatalogValueText.Number(number)),
            FormQuestionType.Date when first.DateValue is { } date => new FormRecordDateValueResponse(date),
            FormQuestionType.YesNo when first.BoolValue is { } boolean => new FormRecordBoolValueResponse(boolean),
            FormQuestionType.Location when rows.Length is 2 or 3 && first.NumberValue is { } latitude && rows[1].NumberValue is { } longitude =>
                new FormRecordLocationValueResponse(latitude, longitude, rows.Length == 3 ? rows[2].NumberValue : null),
            FormQuestionType.Choice or FormQuestionType.MultiChoice =>
                new FormRecordChoicesValueResponse([.. rows.Where(row => row.ChoiceId is not null).Select(row => ToChoice(schema, row))]),
            _ => null,
        };
    }

    private static FormRecordChoiceResponse ToChoice(FormRecordSchema schema, FormRecordValueRow row)
    {
        var catalog = row.CatalogId is { } catalogId ? schema.CatalogsById.GetValueOrDefault(catalogId) : null;
        var label = row.ChoiceLabel == string.Empty && catalog?.Source == FormCatalogSource.Members
            ? FormsTexts.Get("RecordExport.Respondent.Unknown")
            : row.ChoiceLabel ?? string.Empty;
        return new FormRecordChoiceResponse(row.ChoiceId!.Value, label, row.ChoiceCode, row.ChoiceDetail, row.ChoiceValue, catalog?.Name,
            [.. FormSealedChoiceField.ListFromJson(row.ChoiceFields).Select(field => new FormRecordChoiceFieldResponse(
                field.Key,
                field.Name,
                field.Type,
                field.Value,
                field.Type == FormCatalogFieldType.Catalog && field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString() : null,
                field.Role))]);
    }

    private sealed record FormRecordPeople(FormRecordRespondentNames Names, IReadOnlyDictionary<Guid, string> Companies);
}
