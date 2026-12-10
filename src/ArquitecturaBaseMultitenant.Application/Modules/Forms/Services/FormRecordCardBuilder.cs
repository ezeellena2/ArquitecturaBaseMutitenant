using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma las tarjetas de respuestas capturadas para el comprobante de «Mensajes» (T16) y para la lectura en lote del chat (§6.8 y B10),
/// resolviendo los nombres actuales de los catálogos en una sola consulta y formateando números y sí/no en el idioma solicitado.
/// </summary>
internal sealed class FormRecordCardBuilder(IFormReader formReader, FormCatalogFieldValuePolicy valuesPolicy)
{
    public async Task<IReadOnlyList<StructuredRecordCard>> BuildCardsAsync(
        IReadOnlyList<FormStoredRecordSnapshotRow> snapshots,
        bool canReadValues,
        string? cultureName,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        if (snapshots.Count == 0) return [];

        if (!canReadValues)
        {
            return
            [
                .. snapshots.Select(row => new StructuredRecordCard(
                    row.RecordId,
                    FormRecord.FormatDisplayNumber(row.Prefix, row.Number),
                    row.FormName,
                    CanReadValues: false,
                    Values: null,
                    VersionNumber: row.VersionNumber)),
            ];
        }

        var culture = await valuesPolicy.CultureAsync(cultureName, ct);
        var parsedQuestions = snapshots.ToDictionary(row => row.RecordId, row => FormDraft.QuestionsFromJson(row.QuestionsJson));

        var catalogIds = snapshots.SelectMany(row => row.Values.Select(val => val.CatalogId))
            .Concat(parsedQuestions.Values.SelectMany(questions => questions.Select(q => q.CatalogId)))
            .OfType<Guid>()
            .Distinct()
            .ToArray();
        var catalogNames = await formReader.ListCatalogNamesAsync(catalogIds, ct);

        return
        [
            .. snapshots.Select(row => BuildSingleCard(
                row,
                parsedQuestions[row.RecordId],
                catalogNames,
                culture)),
        ];
    }

    private StructuredRecordCard BuildSingleCard(
        FormStoredRecordSnapshotRow snapshot,
        IReadOnlyList<FormDraftQuestion> questions,
        IReadOnlyDictionary<Guid, string> catalogNames,
        DisplayFormatContext culture)
    {
        var valuesByField = snapshot.Values
            .GroupBy(val => val.FieldId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<FormStoredRecordValueRow>)[.. group.OrderBy(v => v.Position)]);

        var cardValues = new List<StructuredRecordCardValue>(questions.Count);
        foreach (var question in questions)
        {
            var structuredType = MapType(question.Type);
            if (structuredType is StructuredQuestionType.Photo or StructuredQuestionType.Document
                || !valuesByField.TryGetValue(question.FieldId, out var rows) || rows.Count == 0)
            {
                cardValues.Add(new StructuredRecordCardValue(question.FieldId, question.Label, structuredType, Value: null));
                continue;
            }

            cardValues.Add(FormatQuestionValue(question, structuredType, rows, catalogNames, culture));
        }

        return new StructuredRecordCard(
            snapshot.RecordId,
            FormRecord.FormatDisplayNumber(snapshot.Prefix, snapshot.Number),
            snapshot.FormName,
            CanReadValues: true,
            Values: cardValues,
            VersionNumber: snapshot.VersionNumber)
        {
            DefinitionId = snapshot.DefinitionId,
        };
    }

    private StructuredRecordCardValue FormatQuestionValue(
        FormDraftQuestion question,
        StructuredQuestionType structuredType,
        IReadOnlyList<FormStoredRecordValueRow> rows,
        IReadOnlyDictionary<Guid, string> catalogNames,
        DisplayFormatContext culture)
    {
        var first = rows[0];
        switch (question.Type)
        {
            case FormQuestionType.ShortText:
            case FormQuestionType.LongText:
                return new StructuredRecordCardValue(question.FieldId, question.Label, structuredType, first.TextValue);

            case FormQuestionType.Number:
                {
                    var canonical = first.NumberValue is { } num ? FormCatalogValueText.Number(num) : null;
                    var formatted = canonical is null
                        ? null
                        : valuesPolicy.NumberOrDateText(canonical, FormCatalogValueType.DecimalNumber, culture) ?? canonical;
                    return new StructuredRecordCardValue(question.FieldId, question.Label, structuredType, formatted);
                }

            case FormQuestionType.Date:
                {
                    var iso = first.DateValue is { } date ? FormCatalogValueText.Date(date) : null;
                    return new StructuredRecordCardValue(question.FieldId, question.Label, structuredType, iso);
                }

            case FormQuestionType.YesNo:
                {
                    var text = first.BoolValue is { } yes ? valuesPolicy.YesOrNoText(yes, culture) : null;
                    return new StructuredRecordCardValue(question.FieldId, question.Label, structuredType, text);
                }

            case FormQuestionType.Choice:
                {
                    var catalogId = first.CatalogId ?? question.CatalogId;
                    var catalogName = catalogId is { } id ? catalogNames.GetValueOrDefault(id) : null;
                    return new StructuredRecordCardValue(
                        question.FieldId,
                        question.Label,
                        structuredType,
                        first.ChoiceLabel,
                        CatalogName: catalogName,
                        Code: first.ChoiceCode,
                        Detail: first.ChoiceDetail);
                }

            default:
                {
                    string[] labels = [.. rows.OrderBy(r => r.Position).Select(r => r.ChoiceLabel).OfType<string>()];
                    var catalogId = first.CatalogId ?? question.CatalogId;
                    var catalogName = catalogId is { } id ? catalogNames.GetValueOrDefault(id) : null;
                    return new StructuredRecordCardValue(
                        question.FieldId,
                        question.Label,
                        structuredType,
                        Value: null,
                        Values: labels,
                        CatalogName: catalogName);
                }
        }
    }

    internal static StructuredQuestionType MapType(FormQuestionType type) => type switch
    {
        FormQuestionType.ShortText => StructuredQuestionType.ShortText,
        FormQuestionType.LongText => StructuredQuestionType.LongText,
        FormQuestionType.Number => StructuredQuestionType.Number,
        FormQuestionType.Date => StructuredQuestionType.Date,
        FormQuestionType.YesNo => StructuredQuestionType.YesNo,
        FormQuestionType.Choice => StructuredQuestionType.Choice,
        FormQuestionType.Photo => StructuredQuestionType.Photo,
        FormQuestionType.Document => StructuredQuestionType.Document,
        _ => StructuredQuestionType.MultiChoice,
    };
}
