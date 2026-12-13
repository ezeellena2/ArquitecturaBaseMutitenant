using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormPdfContentBuilder(DisplayFormatter formatter, ITimeZoneCatalog timeZones,
    IStoredFileReader storedFiles, IFileStore objects)
{
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<byte[]>>> ReadPhotosAsync(FormPdfRecord record, CancellationToken ct)
    {
        var photos = new Dictionary<Guid, IReadOnlyList<byte[]>>();
        if (!record.Design.IncludePhotos) return photos;

        var selected = FormPdfFieldsPolicy.Sections(record.Design, record.Questions).SelectMany(section => section.Questions);
        foreach (var question in selected.Where(question => question.Type == FormQuestionType.Photo))
        {
            if (record.Values.GetValueOrDefault(question.FieldId) is not FormRecordFilesValueResponse files) continue;
            var images = new List<byte[]>(files.Files.Count);
            foreach (var file in files.Files.Where(file => file.Kind == StructuredRecordFileKind.Image))
            {
                var stored = await storedFiles.FindActiveAsync(StructuredAnswerRules.RecordFileUse, file.Id, ct);
                if (stored is null && record.RecordId is { } id)
                    stored = await storedFiles.FindRetainedAsync(StructuredAnswerRules.RecordFileUse, new(file.Id, id), ct);
                if (stored is null) continue;
                await using var stream = await objects.OpenReadAsync(stored.ThumbnailKey ?? stored.StorageKey, ct);
                if (stream is null) continue;
                using var image = new MemoryStream();
                await stream.CopyToAsync(image, ct);
                images.Add(image.ToArray());
            }
            photos.Add(question.FieldId, images);
        }
        return photos;
    }

    public async Task<FormPdfContent> BuildAsync(FormPdfRecord record, string language,
        IReadOnlyDictionary<Guid, IReadOnlyList<byte[]>> photos, bool includeLocation, CancellationToken ct)
    {
        var context = await formatter.CreateAsync(language, record.TimeZoneId, ct);
        var amounts = formatter.CreateMoneyBatch(context);
        var zone = await timeZones.FindAsync(record.TimeZoneId, ct);
        var stamp = formatter.FormatInstant(record.SubmittedAtUtc, context);
        if (zone is not null) stamp += $" ({context.Profile.Translate(zone.Translations, translation => translation.Culture).City})";

        var sections = new List<FormPdfContentSection>();
        foreach (var section in FormPdfFieldsPolicy.Sections(record.Design, record.Questions))
        {
            var fields = new List<FormPdfField>();
            foreach (var question in section.Questions)
            {
                var value = record.Values.GetValueOrDefault(question.FieldId);
                if (value is FormRecordHiddenValueResponse) continue;
                if (value is FormRecordLocationValueResponse location)
                {
                    if (includeLocation)
                        fields.Add(FormPdfFieldsPolicy.Location(question.Label, location.Latitude, location.Longitude,
                            location.AccuracyMeters, formatter, context));
                    continue;
                }
                await AddAsync(fields, record, question, value, context, amounts, photos.GetValueOrDefault(question.FieldId), ct);
            }
            if (fields.Count > 0) sections.Add(new FormPdfContentSection(section.Title, fields));
        }

        var approvedBy = record.Approver is null ? null : DisplayFormatter.FormatResource(
            FormsTexts.Get("Pdf.ApprovedBy", context.Profile), context.Profile, record.Approver);
        return new FormPdfContent(record.Design.Name, record.Number + " · " + stamp, record.Design, record.Organization, sections, approvedBy);
    }

    private async Task AddAsync(List<FormPdfField> fields, FormPdfRecord record, FormDraftQuestion question,
        FormRecordValueResponse? value, DisplayFormatContext context, DisplayFormatter.MoneyBatch amounts,
        IReadOnlyList<byte[]>? images, CancellationToken ct)
    {
        if (value is FormRecordRowsValueResponse { Rows: { Count: > 0 } items })
        {
            fields.Add(new FormPdfField(question.Label, [], await TableAsync(record, question.FieldId, items, context, amounts, ct)));
            return;
        }
        if (value is FormRecordFilesValueResponse files && question.Type == FormQuestionType.Photo)
        {
            var photoCount = DisplayFormatter.FormatResource(FormsTexts.Get("Pdf.PhotoCount", context.Profile), context.Profile,
                formatter.FormatDecimal(files.Files.Count, 0, context));
            fields.Add(new FormPdfField(question.Label, images is { Count: > 0 } ? [] : [photoCount], Images: images));
            return;
        }

        var text = await FormatAsync(record, question, value, context, amounts, ct);
        fields.Add(new FormPdfField(question.Label, [text]));
        if (value is FormRecordChoicesValueResponse choice)
        {
            foreach (var group in CatalogFields(choice.Choices).GroupBy(field => field.Key, StringComparer.Ordinal))
            {
                var label = FormRecordColumnsBuilder.SubcolumnLabel(question.Label, group.First().Name);
                fields.Add(new FormPdfField(label, [.. group.Select(field => FieldText(field, context))]));
            }
        }
    }

    private async Task<FormPdfTable> TableAsync(FormPdfRecord record, Guid blockId, IReadOnlyList<FormRecordItemResponse> items,
        DisplayFormatContext context, DisplayFormatter.MoneyBatch amounts, CancellationToken ct)
    {
        var columns = record.Questions.Where(question => question.RowsOf == blockId).Select(child => (Question: child,
            Data: CatalogFields(items.Select(item => item.Values.GetValueOrDefault(child.FieldId))
                .OfType<FormRecordChoicesValueResponse>().SelectMany(answer => answer.Choices))
                .DistinctBy(field => field.Key, StringComparer.Ordinal).ToArray())).ToArray();
        var heading = FormsTexts.Get("RecordExport.Header.Item", context.Profile);
        var headings = new[] { heading }.Concat(columns.SelectMany(column => new[] { column.Question.Label }
            .Concat(column.Data.Select(field => FormRecordColumnsBuilder.SubcolumnLabel(column.Question.Label, field.Name))))).ToArray();
        var rows = new List<IReadOnlyList<string>>(items.Count);
        foreach (var item in items)
        {
            var cells = new List<string>(headings.Length) { formatter.FormatDecimal(item.Position + 1, 0, context) };
            foreach (var column in columns)
            {
                var value = item.Values.GetValueOrDefault(column.Question.FieldId);
                cells.Add(await FormatAsync(record, column.Question, value, context, amounts, ct));
                var data = value is FormRecordChoicesValueResponse answer ? CatalogFields(answer.Choices).ToLookup(field => field.Key) : null;
                cells.AddRange(column.Data.Select(field => data is null ? string.Empty
                    : string.Join(" · ", data[field.Key].Select(cell => FieldText(cell, context)))));
            }
            rows.Add(cells);
        }
        return new FormPdfTable(headings, rows);
    }

    private async ValueTask<string> FormatAsync(FormPdfRecord record, FormDraftQuestion question, FormRecordValueResponse? value,
        DisplayFormatContext context, DisplayFormatter.MoneyBatch amounts, CancellationToken ct) => value switch
        {
            FormRecordTextValueResponse text => text.Text,
            FormRecordBoolValueResponse answer => formatter.FormatBoolean(answer.Bool, context),
            FormRecordDateValueResponse answer => formatter.FormatDate(answer.Date, context),
            FormRecordNumberValueResponse answer when FormCatalogValueText.TryParseNumber(answer.Number, false, out var number) =>
                formatter.FormatDecimal(number, FormRecordColumnsBuilder.DecimalsOf(question) ?? Scale(number), context),
            FormRecordMoneyValueResponse money => await amounts.FormatMoneyAsync(new Money(money.Amount, CurrencyCode.Create(money.Currency).Value), ct),
            FormRecordChoicesValueResponse answer => string.Join(" · ", answer.Choices.Select(choice => ChoiceText(record, question, choice, context))),
            FormRecordFilesValueResponse answer => string.Join(" · ", answer.Files.Select(file => file.Name)),
            _ => FormsTexts.Get("Pdf.Unanswered", context.Profile),
        };

    private string ChoiceText(FormPdfRecord record, FormDraftQuestion question, FormRecordChoiceResponse choice, DisplayFormatContext context)
    {
        if (question.CatalogId is not { } id || !record.Catalogs.TryGetValue(id, out var catalog))
            return choice.Label;
        if (choice.Label.Length == 0 && catalog.Source == FormCatalogSource.Members)
            return FormsTexts.Get("RecordExport.Respondent.Unknown", context.Profile);
        return catalog.ValueType == FormCatalogValueType.Text || choice.Value is not { } value ? choice.Label
            : choice.Label + " · " + TypedText(value, catalog.ValueType == FormCatalogValueType.Date, context);
    }

    private string FieldText(FormRecordChoiceFieldResponse field, DisplayFormatContext context)
    {
        if (field.Value.ValueKind is JsonValueKind.False or JsonValueKind.True)
            return formatter.FormatBoolean(field.Value.GetBoolean(), context);
        var text = field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString()! : field.Value.GetRawText();
        return field.Type is FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber or FormCatalogFieldType.Date
            ? TypedText(text, field.Type == FormCatalogFieldType.Date, context) : field.Text ?? text;
    }

    private string TypedText(string text, bool date, DisplayFormatContext context)
    {
        if (date) return FormCatalogValueText.TryParseDate(text, out var day) ? formatter.FormatDate(day, context) : text;
        return FormCatalogValueText.TryParseNumber(text, false, out var number)
            ? formatter.FormatDecimal(number, Scale(number), context) : text;
    }

    private static int Scale(decimal number) => (decimal.GetBits(number)[3] >> 16) & 0xFF;

    private static IEnumerable<FormRecordChoiceFieldResponse> CatalogFields(IEnumerable<FormRecordChoiceResponse> choices) =>
        choices.SelectMany(choice => choice.Fields).Where(field => field.Role == FormCatalogFieldRole.Data
            && field.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined));
}
