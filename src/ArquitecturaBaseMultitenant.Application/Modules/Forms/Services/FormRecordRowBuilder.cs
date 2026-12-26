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
    /// Arma y entrega las respuestas de un lote de a una, soltando los valores de cada respuesta al pasar a la siguiente para
    /// mantener acotada la memoria viva durante la exportación a Excel.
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
        var valuesByRecord = GroupByKey(values, value => value.RecordId);
        var filesByRecord = files is ICollection<FormRecordFileRow> { Count: 0 } ? null : GroupByKey(files, file => file.RecordId);
        var itemsByRecord = itemValues is { Count: > 0 } ? GroupByKey(itemValues, item => item.Value.RecordId) : null;
        return StreamRows(schema, rows, people, valuesByRecord, filesByRecord, itemsByRecord);
    }

    private static IEnumerable<FormRecordRowResponse> StreamRows(
        FormRecordSchema schema,
        IReadOnlyList<FormRecordPageRow> rows,
        FormRecordPeople people,
        Dictionary<Guid, List<FormRecordValueRow>> valuesByRecord,
        Dictionary<Guid, List<FormRecordFileRow>>? filesByRecord,
        Dictionary<Guid, List<FormRecordRowValueRow>>? itemsByRecord)
    {
        foreach (var row in rows)
        {
            valuesByRecord.Remove(row.Id, out var rowValues);
            List<FormRecordFileRow>? rowFiles = null;
            filesByRecord?.Remove(row.Id, out rowFiles);
            List<FormRecordRowValueRow>? rowItems = null;
            itemsByRecord?.Remove(row.Id, out rowItems);
            yield return Row(schema, row, people, rowValues ?? [], rowFiles, rowItems);
        }
    }

    private static Dictionary<Guid, List<T>> GroupByKey<T>(IEnumerable<T> items, Func<T, Guid> keySelector)
    {
        var grouped = new Dictionary<Guid, List<T>>();
        foreach (var item in items)
        {
            var id = keySelector(item);
            if (!grouped.TryGetValue(id, out var list))
            {
                list = [];
                grouped[id] = list;
            }
            list.Add(item);
        }
        return grouped;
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
        IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow>? files,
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
        var questions = schema.VersionsById[versionId].Questions;
        var (single, multi) = IndexValuesByField(values, questions.Count);
        var filesByField = IndexFilesByField(files);
        var byBlock = itemValues is null ? null : GroupByKey(itemValues, value => value.BlockFieldId);
        var result = new Dictionary<Guid, FormRecordValueResponse?>(questions.Count);
        foreach (var question in questions)
        {
            if (question.RowsOf is not null) continue;
            var fieldId = question.FieldId;
            if (hiddenFieldIds?.Contains(fieldId) == true)
            {
                result[fieldId] = new FormRecordHiddenValueResponse();
            }
            else if (question.Type is FormQuestionType.Photo or FormQuestionType.Document)
            {
                result[fieldId] = filesByField is not null && filesByField.TryGetValue(fieldId, out var fieldFiles)
                    ? BuildFilesValue(fieldFiles)
                    : null;
            }
            else if (multi is not null && multi.TryGetValue(fieldId, out var multipleRows))
            {
                multipleRows.Sort(static (left, right) => left.Position.CompareTo(right.Position));
                result[fieldId] = question.Type == FormQuestionType.Rows && multipleRows[0].NumberValue is { } multiCount
                    ? BlockValue(schema, questions, fieldId, (int)multiCount, byBlock?.GetValueOrDefault(fieldId))
                    : ToValue(schema, multipleRows);
            }
            else if (single.TryGetValue(fieldId, out var singleRow))
            {
                result[fieldId] = question.Type == FormQuestionType.Rows && singleRow.NumberValue is { } count
                    ? BlockValue(schema, questions, fieldId, (int)count, byBlock?.GetValueOrDefault(fieldId))
                    : ToSingleValue(schema, singleRow);
            }
            else
            {
                result[fieldId] = null;
            }
        }

        return result;
    }

    private static (Dictionary<Guid, FormRecordValueRow> Single, Dictionary<Guid, List<FormRecordValueRow>>? Multi)
        IndexValuesByField(IEnumerable<FormRecordValueRow> values, int capacity)
    {
        var single = new Dictionary<Guid, FormRecordValueRow>(capacity);
        Dictionary<Guid, List<FormRecordValueRow>>? multi = null;
        foreach (var value in values)
        {
            if (multi is not null && multi.TryGetValue(value.FieldId, out var list))
            {
                list.Add(value);
            }
            else if (single.TryGetValue(value.FieldId, out var first))
            {
                (multi ??= [])[value.FieldId] = [first, value];
            }
            else
            {
                single[value.FieldId] = value;
            }
        }
        return (single, multi);
    }

    private static Dictionary<Guid, List<FormRecordFileRow>>? IndexFilesByField(IEnumerable<FormRecordFileRow>? files) =>
        files is null or ICollection<FormRecordFileRow> { Count: 0 } ? null : GroupByKey(files, file => file.FieldId);

    private static FormRecordFilesValueResponse BuildFilesValue(List<FormRecordFileRow> fieldFiles)
    {
        if (fieldFiles.Count > 1) fieldFiles.Sort(static (left, right) => left.Position.CompareTo(right.Position));
        return new FormRecordFilesValueResponse([.. fieldFiles.Select(file => file.ToResponse())]);
    }

    private static FormRecordRowsValueResponse BlockValue(FormRecordSchema schema, IReadOnlyList<FormDraftQuestion> questions,
        Guid blockId, int count, List<FormRecordRowValueRow>? itemValues)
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
                row[child.FieldId] = values.TryGetValue((position, child.FieldId), out var value) ? ToSingleValue(schema, value) : null;
            }

            items[position] = new FormRecordItemResponse(position, row);
        }

        return new FormRecordRowsValueResponse(count, items);
    }

    private static FormRecordValueResponse? ToSingleValue(FormRecordSchema schema, FormRecordValueRow first) => first.Type switch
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
        FormQuestionType.Choice or FormQuestionType.MultiChoice =>
            new FormRecordChoicesValueResponse(first.ChoiceId is not null ? [ToChoice(schema, first)] : []),
        _ => null,
    };

    private static FormRecordValueResponse? ToValue(FormRecordSchema schema, List<FormRecordValueRow> rows)
    {
        var first = rows[0];
        if (first.Type == FormQuestionType.Location)
        {
            return rows.Count is 2 or 3 && first.NumberValue is { } latitude && rows[1].NumberValue is { } longitude
                ? new FormRecordLocationValueResponse(latitude, longitude, rows.Count == 3 ? rows[2].NumberValue : null)
                : null;
        }
        if (first.Type is FormQuestionType.Choice or FormQuestionType.MultiChoice)
        {
            return new FormRecordChoicesValueResponse([.. rows.Where(row => row.ChoiceId is not null).Select(row => ToChoice(schema, row))]);
        }
        return ToSingleValue(schema, first);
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
