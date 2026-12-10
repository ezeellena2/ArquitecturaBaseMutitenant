using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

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
    public async Task<IReadOnlyList<FormRecordRowResponse>> BuildManyAsync(FormRecordSchema schema, IReadOnlyList<FormRecordPageRow> rows,
        IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow> files, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(files);
        if (rows.Count == 0) return [];

        var people = await PeopleAsync(rows, null, ct);
        var valuesByRecord = values.ToLookup(value => value.RecordId);
        var filesByRecord = files.ToLookup(file => file.RecordId);
        return [.. rows.Select(row => Row(schema, row, people, valuesByRecord[row.Id], filesByRecord[row.Id]))];
    }

    /// <summary>
    /// La fila de una sola respuesta (su detalle, B7) y los nombres leídos para armarla: con <paramref name="account"/>, el de esa
    /// cuenta también (quien la mandó por WhatsApp), en el mismo pedido que el de quien cargó.
    /// </summary>
    public async Task<(FormRecordRowResponse Row, FormRecordRespondentNames Names)> BuildOneAsync(FormRecordSchema schema,
        FormRecordPageRow row, IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow> files, Guid? account,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(files);
        var people = await PeopleAsync([row], account, ct);
        return (Row(schema, row, people, values, files), people.Names);
    }

    // Los nombres de quienes cargaron (y de una cuenta más) y los de sus empresas: un pedido de cada uno, y ninguno sin ids.
    private async Task<FormRecordPeople> PeopleAsync(IReadOnlyCollection<FormRecordPageRow> rows, Guid? account, CancellationToken ct)
    {
        var companyIds = rows.SelectMany(row => row.CompanyIds).Distinct().ToArray();
        var named = rows.Select(row => (row.RespondentKind, row.RespondentId));
        var names = await respondents.FindNamesAsync(account is null ? named : named.Append((FormRespondentKind.Member, account)), ct);
        var companies = companyIds.Length == 0
            ? new Dictionary<Guid, string>()
            : (await members.ListCompaniesByIdAsync(companyIds, ct)).ToDictionary(company => company.Id, company => company.Name);
        return new FormRecordPeople(names, companies);
    }

    private static FormRecordRowResponse Row(FormRecordSchema schema, FormRecordPageRow row, FormRecordPeople people,
        IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow> files) => new(
        row.Id,
        FormRecord.FormatDisplayNumber(schema.Response.Prefix, row.Number),
        schema.VersionsById[row.VersionId].Number,
        row.SubmittedAtUtc,
        row.Channel,
        people.Names.Respondent(row.RespondentKind, row.RespondentId),
        [.. row.CompanyIds.Where(people.Companies.ContainsKey).Select(id => new FormRecordCompanyResponse(id, people.Companies[id]))],
        BuildValues(schema, row.VersionId, values, files));

    /// <summary>
    /// Los valores de una respuesta en la forma de su versión: cada pregunta de esa versión con su valor, o <c>null</c> si quedó sin
    /// responder; «elegir varias» en el orden elegido, con los datos sellados de cada opción.
    /// </summary>
    public static IReadOnlyDictionary<Guid, FormRecordValueResponse?> BuildValues(FormRecordSchema schema, Guid versionId,
        IEnumerable<FormRecordValueRow> values, IEnumerable<FormRecordFileRow>? files = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(values);
        var byField = values.GroupBy(value => value.FieldId)
            .ToDictionary(group => group.Key, group => group.OrderBy(value => value.Position).ToArray());
        var filesByField = (files ?? []).ToLookup(file => file.FieldId);
        var result = new Dictionary<Guid, FormRecordValueResponse?>();
        foreach (var question in schema.VersionsById[versionId].Questions)
        {
            var fieldId = question.FieldId;
            if (question.Type is FormQuestionType.Photo or FormQuestionType.Document)
            {
                result[fieldId] = filesByField.Contains(fieldId)
                    ? new FormRecordFilesValueResponse([.. filesByField[fieldId].OrderBy(file => file.Position).Select(ToFile)])
                    : null;
            }
            else
            {
                result[fieldId] = byField.TryGetValue(fieldId, out var rows) ? ToValue(schema, rows) : null;
            }
        }

        return result;
    }

    private static StructuredRecordFileResponse ToFile(FormRecordFileRow file) => new(
        file.FileId,
        file.FieldId,
        FileNamePolicy.ForDownload(file.FileName, file.MediaType, file.FileId.ToString("N")),
        FileMediaTypes.Images.Contains(file.MediaType, StringComparer.Ordinal) ? StructuredRecordFileKind.Image : StructuredRecordFileKind.Document,
        file.MediaType,
        file.ByteLength,
        file.HasThumbnail);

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
            field.Type == FormCatalogFieldType.Catalog && field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString() : null,
            field.Role))]);

    private sealed record FormRecordPeople(FormRecordRespondentNames Names, IReadOnlyDictionary<Guid, string> Companies);
}
