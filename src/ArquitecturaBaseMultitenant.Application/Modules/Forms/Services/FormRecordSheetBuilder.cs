using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma la hoja del Excel de las respuestas con el esquema fijo del pedido (E15, B8, «El Excel»): la hoja «Respuestas» y los
/// encabezados en el idioma del pedido; N°, Recibida (fecha y hora en la zona de quien exporta), Cargó con el nombre, «Es cliente» si
/// alguna fila es de un cliente (206), Canal y Empresas; después cada pregunta del esquema y, en un catálogo tipado, «pregunta · valor»
/// con el valor canónico, y una columna por campo sellado. Con <c>Visible</c>, solo las claves de «Columnas» que llegan. Números,
/// fechas y sí/no van como tipos de Excel, como la exportación de un catálogo (<see cref="FormCatalogExportBuilder.ValueCell"/>: más de
/// 15 cifras significativas, como texto); «elegir varias», en una celda unida con «; ». Una pregunta sin respuesta es una celda vacía,
/// y una que no existía en la versión de la respuesta, «—». El archivo es <c>&lt;formulario&gt;-&lt;aaaa-mm-dd&gt;.xlsx</c> con la
/// fecha de hoy en la zona de quien exporta.
/// </summary>
internal sealed class FormRecordSheetBuilder(DisplayFormatter formatter, ITimeZoneService zones, TimeProvider clock)
{
    private const string Separator = "; ";
    private const string SubmittedAtKey = "submittedAtUtc";
    private const string RespondentKey = "respondent";
    private const string ChannelKey = "channel";
    private const string CompaniesKey = "companies";

    /// <summary>
    /// La hoja de <paramref name="schema"/> en la cultura del pedido y la zona <paramref name="timeZoneId"/>; con
    /// <paramref name="withCustomer"/>, la columna «Es cliente».
    /// </summary>
    public async Task<FormRecordSheet> CreateAsync(FormRecordSchema schema, FormRecordExportColumns columns,
        IReadOnlyCollection<string>? visibleKeys, bool withCustomer, string timeZoneId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);
        var culture = await formatter.CreateForCurrentCultureAsync(timeZoneId, ct);
        var visible = columns == FormRecordExportColumns.Visible ? new HashSet<string>(visibleKeys ?? [], StringComparer.Ordinal) : null;
        var texts = new SheetTexts(culture.Profile, formatter.FormatBoolean(true, culture), formatter.FormatBoolean(false, culture),
            new FormRecordCell(FormsTexts.Get("RecordExport.NotAsked", culture.Profile)));
        bool Shows(string key) => visible is null || visible.Contains(key);

        FormRecordSheetColumn[] sheetColumns =
        [
            .. FixedColumns(Shows, withCustomer, texts, timeZoneId),
            .. schema.Questions.SelectMany(question => QuestionColumns(schema, question, Shows, texts)),
        ];
        var today = DateOnly.FromDateTime(zones.ConvertToLocal(clock.GetUtcNow().UtcDateTime, timeZoneId));
        return new FormRecordSheet(
            new FormRecordSheetLayout(texts.Get("RecordExport.SheetName"), [.. sheetColumns.Select(column => column.Header)]),
            FormCatalogExportBuilder.FileName(schema.Response.FormName + "-" + FormCatalogValueText.Date(today)),
            [.. sheetColumns.Select(column => column.Cell)]);
    }

    private IEnumerable<FormRecordSheetColumn> FixedColumns(Func<string, bool> shows, bool withCustomer, SheetTexts texts,
        string timeZoneId)
    {
        yield return new(texts.Get("RecordExport.Header.Number"), row => new FormRecordCell(row.DisplayNumber));
        if (shows(SubmittedAtKey))
        {
            var format = ExcelDateTimeFormat(texts.Profile.Entry.DateTimePattern);
            yield return new(texts.Get("RecordExport.Header.Received"),
                row => new FormRecordCell(null, Timestamp: zones.ConvertToLocal(row.SubmittedAtUtc, timeZoneId), Format: format));
        }

        if (shows(RespondentKey))
            yield return new(texts.Get("RecordExport.Header.Respondent"), row => new FormRecordCell(RespondentName(row.Respondent, texts)));
        if (withCustomer)
            yield return new(texts.Get("RecordExport.Header.Customer"),
                row => row.Respondent.Kind == FormRespondentKind.Contact ? new FormRecordCell(texts.Yes) : texts.NotAsked);
        if (shows(ChannelKey))
            yield return new(texts.Get("RecordExport.Header.Channel"),
                row => new FormRecordCell(FormsTexts.Find("RecordExport.Channel." + row.Channel, texts.Profile) ?? row.Channel));
        if (shows(CompaniesKey))
            yield return new(texts.Get("RecordExport.Header.Companies"),
                row => Joined(row.Companies.Select(company => company.Name)));
    }

    // La pregunta, su valor canónico si es de un catálogo tipado y sus campos sellados; cada uno, si va.
    private static IEnumerable<FormRecordSheetColumn> QuestionColumns(FormRecordSchema schema, FormRecordSchemaQuestion question,
        Func<string, bool> shows, SheetTexts texts)
    {
        var multiple = question.Type == FormQuestionType.MultiChoice;
        if (shows(question.ColumnKey))
        {
            yield return new(question.Label, row => Answer(row, question, texts, value => ValueCell(value, texts)));
            if (question.CatalogId is { } catalogId && schema.CatalogsById.TryGetValue(catalogId, out var catalog)
                && catalog.ValueType != FormCatalogValueType.Text)
                yield return new(FormRecordColumnsBuilder.SubcolumnLabel(question.Label, texts.Get("CatalogImport.Header.Value")),
                    row => Answer(row, question, texts, value => CatalogValueCell(value, catalog.ValueType, multiple, texts)));
        }

        foreach (var subcolumn in question.Subcolumns.Where(subcolumn => shows(subcolumn.ColumnKey)))
            yield return new(subcolumn.Label, row => Answer(row, question, texts, value => SealedFieldCell(value, subcolumn, multiple, texts)));
    }

    // «—» si la pregunta no existía en la versión de la respuesta; vacía si quedó sin responder.
    private static FormRecordCell Answer(FormRecordRowResponse row, FormRecordSchemaQuestion question, SheetTexts texts,
        Func<FormRecordValueResponse, FormRecordCell> cell) =>
        !row.Values.TryGetValue(question.FieldId, out var value) ? texts.NotAsked : value is null ? FormRecordCell.Blank : cell(value);

    private static FormRecordCell ValueCell(FormRecordValueResponse value, SheetTexts texts) => value switch
    {
        FormRecordTextValueResponse text => new FormRecordCell(text.Text),
        FormRecordNumberValueResponse number => Typed(number.Number, FormCatalogValueType.DecimalNumber, texts),
        FormRecordDateValueResponse date => Typed(FormCatalogValueText.Date(date.Date), FormCatalogValueType.Date, texts),
        FormRecordBoolValueResponse boolean => new FormRecordCell(null, Boolean: boolean.Bool),
        FormRecordChoicesValueResponse choices => Joined(choices.Choices.Select(choice => choice.Label)),
        FormRecordFilesValueResponse files => new FormRecordCell(
            DisplayFormatter.FormatResource("{0}: {1}", texts.Profile, files.Files.Count,
                string.Join(Separator, files.Files.Select(file => file.Name)))),
        _ => FormRecordCell.Blank,
    };

    // El valor canónico de la opción de un catálogo tipado: con su tipo si se eligió una; unidos con «; » en «elegir varias».
    private static FormRecordCell CatalogValueCell(FormRecordValueResponse value, FormCatalogValueType valueType, bool multiple,
        SheetTexts texts)
    {
        if (value is not FormRecordChoicesValueResponse { Choices: var choices }) return FormRecordCell.Blank;
        string[] values = [.. choices.Select(choice => choice.Value).OfType<string>()];
        if (multiple || values.Length != 1) return Joined(values);
        return Typed(values[0], valueType, texts);
    }

    // El dato sellado de la opción elegida: con su tipo si se eligió una; su texto, unido con «; », en «elegir varias».
    private static FormRecordCell SealedFieldCell(FormRecordValueResponse value, FormRecordSchemaSubcolumn subcolumn, bool multiple,
        SheetTexts texts)
    {
        if (value is not FormRecordChoicesValueResponse { Choices: var choices }) return FormRecordCell.Blank;
        FormRecordChoiceFieldResponse[] fields =
        [
            .. choices.Select(choice => choice.Fields.FirstOrDefault(field => string.Equals(field.Key, subcolumn.Key, StringComparison.Ordinal)))
                .OfType<FormRecordChoiceFieldResponse>()
                .Where(field => field.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)),
        ];
        if (!multiple && fields.Length == 1) return SealedCell(fields[0], texts);
        return Joined(fields.Select(field => SealedText(field, texts)));
    }

    private static FormRecordCell SealedCell(FormRecordChoiceFieldResponse field, SheetTexts texts)
    {
        var text = field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString()! : null;
        return field.Type switch
        {
            FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber
                when text is not null && FormCatalogValueText.TryParseNumber(text, wholeNumber: false, out _) =>
                Typed(text, FormCatalogValueType.DecimalNumber, texts),
            FormCatalogFieldType.Date when text is not null && FormCatalogValueText.TryParseDate(text, out _) =>
                Typed(text, FormCatalogValueType.Date, texts),
            FormCatalogFieldType.YesNo when field.Value.ValueKind is JsonValueKind.True or JsonValueKind.False =>
                new FormRecordCell(null, Boolean: field.Value.GetBoolean()),
            _ => new FormRecordCell(SealedText(field, texts)),
        };
    }

    // El texto de un dato sellado: el de la opción fuente, el sí o no de la cultura, o el valor tal como se guardó.
    private static string SealedText(FormRecordChoiceFieldResponse field, SheetTexts texts) => field.Value.ValueKind switch
    {
        _ when field.Text is not null => field.Text,
        JsonValueKind.True => texts.Yes,
        JsonValueKind.False => texts.No,
        JsonValueKind.String => field.Value.GetString()!,
        _ => field.Value.GetRawText(),
    };

    private static FormRecordCell Typed(string canonical, FormCatalogValueType valueType, SheetTexts texts)
    {
        var cell = FormCatalogExportBuilder.ValueCell(canonical, valueType, texts.Profile);
        return new FormRecordCell(cell.Text, cell.Number, cell.Date, Format: cell.Format);
    }

    private static FormRecordCell Joined(IEnumerable<string> texts)
    {
        var joined = string.Join(Separator, texts);
        return joined.Length == 0 ? FormRecordCell.Blank : new FormRecordCell(joined);
    }

    // Cargó lleva el nombre, como la planilla: sin dato, «Cliente» si es un cliente y «Persona sin información» si no (precisión 6).
    private static string RespondentName(FormRecordRespondentResponse respondent, SheetTexts texts) =>
        respondent.Name?.Trim() is { Length: > 0 } name
            ? name
            : texts.Get(respondent.Kind == FormRespondentKind.Contact ? "RecordExport.Respondent.Customer" : "RecordExport.Respondent.Unknown");

    // El patrón de fecha y hora de la cultura como formato de Excel: «dd/MM/yyyy, HH:mm» → «dd/mm/yyyy\, hh:mm» (los minutos los
    // distingue Excel por ir después de la hora) y «tt» → «AM/PM».
    internal static string ExcelDateTimeFormat(string pattern) =>
        pattern.ToLowerInvariant().Replace("tt", "AM/PM", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal);

    private sealed record SheetTexts(CultureProfile Profile, string Yes, string No, FormRecordCell NotAsked)
    {
        public string Get(string key) => FormsTexts.Get(key, Profile);

        public override string ToString() => nameof(SheetTexts);
    }
}

/// <summary>Una columna de la hoja: su encabezado y cómo se arma su celda en cada fila.</summary>
internal sealed record FormRecordSheetColumn(string Header, Func<FormRecordRowResponse, FormRecordCell> Cell)
{
    public override string ToString() => nameof(FormRecordSheetColumn);
}

/// <summary>La hoja ya decidida: el nombre y los encabezados, el nombre del archivo y las celdas de cada fila, en orden.</summary>
internal sealed class FormRecordSheet(FormRecordSheetLayout layout, string fileName,
    IReadOnlyList<Func<FormRecordRowResponse, FormRecordCell>> cells)
{
    public FormRecordSheetLayout Layout { get; } = layout;

    public string FileName { get; } = fileName;

    public IReadOnlyList<FormRecordCell> Row(FormRecordRowResponse row) => [.. cells.Select(cell => cell(row))];

    public override string ToString() => nameof(FormRecordSheet);
}
