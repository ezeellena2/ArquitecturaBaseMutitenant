using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma las tarjetas de respuestas capturadas para el comprobante de «Mensajes» (T16) y para la lectura en lote del chat (§6.8 y B10),
/// resolviendo los nombres actuales de los catálogos en una sola consulta y formateando números y sí/no en el idioma solicitado.
/// </summary>
internal sealed class FormRecordCardBuilder(IFormReader formReader, FormCatalogFieldValuePolicy valuesPolicy, DisplayFormatter formatter)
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
            .Concat(snapshots.SelectMany(row => row.ItemValues.Select(item => item.Value.CatalogId)))
            .Concat(parsedQuestions.Values.SelectMany(questions => questions.Select(q => q.CatalogId)))
            .OfType<Guid>()
            .Distinct()
            .ToArray();
        var catalogNames = await formReader.ListCatalogNamesAsync(catalogIds, ct);

        var moneyBatch = formatter.CreateMoneyBatch(culture);
        var cards = new List<StructuredRecordCard>(snapshots.Count);
        foreach (var snapshot in snapshots)
        {
            cards.Add(await BuildSingleCardAsync(snapshot, parsedQuestions[snapshot.RecordId], catalogNames, culture, moneyBatch, ct));
        }
        return cards;
    }

    private async Task<StructuredRecordCard> BuildSingleCardAsync(
        FormStoredRecordSnapshotRow snapshot,
        IReadOnlyList<FormDraftQuestion> questions,
        IReadOnlyDictionary<Guid, string> catalogNames,
        DisplayFormatContext culture,
        DisplayFormatter.MoneyBatch moneyBatch,
        CancellationToken ct)
    {
        var valuesByField = snapshot.Values
            .GroupBy(val => val.FieldId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<FormStoredRecordValueRow>)[.. group.OrderBy(v => v.Position)]);

        var hidden = snapshot.HiddenFieldIds.ToHashSet();
        var cardValues = new List<StructuredRecordCardValue>(questions.Count);
        foreach (var question in questions)
        {
            if (question.RowsOf is not null || hidden.Contains(question.FieldId)) continue;
            var structuredType = MapType(question.Type);
            if (structuredType is StructuredQuestionType.Photo or StructuredQuestionType.Document
                || !valuesByField.TryGetValue(question.FieldId, out var rows) || rows.Count == 0)
            {
                cardValues.Add(new StructuredRecordCardValue(question.FieldId, question.Label, structuredType, Value: null));
                continue;
            }

            var cardValue = question.Type switch
            {
                FormQuestionType.Rows => new StructuredRecordCardValue(question.FieldId, question.Label, structuredType, Value: null,
                    Values: await FormatItemsAsync(question, rows[0].NumberValue, snapshot.ItemValues, questions, catalogNames, culture, moneyBatch, ct)),
                FormQuestionType.Calculation => new StructuredRecordCardValue(question.FieldId, question.Label, structuredType,
                    await FormatCalculatedAsync(question, rows[0], culture, moneyBatch, ct)),
                _ => FormatQuestionValue(question, structuredType, rows, catalogNames, culture),
            };
            cardValues.Add(cardValue);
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

    private async Task<IReadOnlyList<string>> FormatItemsAsync(
        FormDraftQuestion block,
        decimal? count,
        IReadOnlyList<FormStoredRecordItemValueRow> itemValues,
        IReadOnlyList<FormDraftQuestion> questions,
        IReadOnlyDictionary<Guid, string> catalogNames,
        DisplayFormatContext culture,
        DisplayFormatter.MoneyBatch moneyBatch,
        CancellationToken ct)
    {
        if (count is not { } quantity || quantity is < 1 or > FormDraftLogic.MaxRows || quantity != decimal.Truncate(quantity)) return [];
        var members = questions.Where(question => question.RowsOf == block.FieldId).ToArray();
        var values = itemValues.Where(item => item.BlockFieldId == block.FieldId)
            .ToDictionary(item => (item.RowPosition, item.Value.FieldId), item => item.Value);
        var lines = new string[(int)quantity];
        for (short position = 0; position < lines.Length; position++)
        {
            var parts = new List<string>(members.Length);
            foreach (var question in members)
            {
                if (!values.TryGetValue((position, question.FieldId), out var stored)) continue;
                var text = question.Type switch
                {
                    FormQuestionType.Calculation => await FormatCalculatedAsync(question, stored, culture, moneyBatch, ct),
                    FormQuestionType.Date when stored.DateValue is { } date => formatter.FormatDate(date, culture),
                    _ => FormatQuestionValue(question, MapType(question.Type), [stored], catalogNames, culture).Value,
                };
                if (!string.IsNullOrWhiteSpace(text)) parts.Add(text);
            }
            // También se conserva el ordinal de un ítem sin valores.
            lines[position] = string.Join(" · ", parts);
        }
        return lines;
    }

    private async ValueTask<string?> FormatCalculatedAsync(FormDraftQuestion question, FormStoredRecordValueRow stored,
        DisplayFormatContext culture, DisplayFormatter.MoneyBatch moneyBatch, CancellationToken ct)
    {
        if (stored.NumberValue is not { } number) return null;
        if (stored.Currency is { } code && CurrencyCode.Create(code) is { IsSuccess: true } currency)
            return await moneyBatch.FormatMoneyAsync(new Money(number, currency.Value), ct);
        return formatter.FormatDecimal(number, question.Calculation?.Decimals ?? 0, culture);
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

            case FormQuestionType.Email:
                var email = Email.Create(first.TextValue);
                return new StructuredRecordCardValue(question.FieldId, question.Label, structuredType,
                    email.IsSuccess ? DisplayFormatter.FormatEmail(email.Value) : null);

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
        FormQuestionType.Email => StructuredQuestionType.Email,
        FormQuestionType.Number => StructuredQuestionType.Number,
        FormQuestionType.Date => StructuredQuestionType.Date,
        FormQuestionType.YesNo => StructuredQuestionType.YesNo,
        FormQuestionType.Choice => StructuredQuestionType.Choice,
        FormQuestionType.Photo => StructuredQuestionType.Photo,
        FormQuestionType.Document => StructuredQuestionType.Document,
        FormQuestionType.Calculation => StructuredQuestionType.Calculation,
        FormQuestionType.Rows => StructuredQuestionType.Rows,
        _ => StructuredQuestionType.MultiChoice,
    };
}
