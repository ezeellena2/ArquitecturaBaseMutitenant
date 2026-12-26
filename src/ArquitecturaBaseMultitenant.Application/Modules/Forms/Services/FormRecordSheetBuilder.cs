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
        IReadOnlyCollection<string>? visibleKeys, bool withCustomer, string timeZoneId, IReadOnlyCollection<Guid> itemBlocks,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);
        var culture = await formatter.CreateForCurrentCultureAsync(timeZoneId, ct);
        var visible = columns == FormRecordExportColumns.Visible ? new HashSet<string>(visibleKeys ?? [], StringComparer.Ordinal) : null;
        var texts = new SheetTexts(culture.Profile, formatter.FormatBoolean(true, culture), formatter.FormatBoolean(false, culture),
            culture.Profile.Entry.DatePattern.ToLowerInvariant(),
            new FormRecordCell(FormsTexts.Get("RecordExport.NotAsked", culture.Profile)),
            new FormRecordCell(FormsTexts.Get("RecordExport.NotShown", culture.Profile)));
        bool Shows(string key) => visible is null || visible.Contains(key);
        var blocks = itemBlocks.ToHashSet();
        var blockByVersion = schema.Versions.SelectMany(version => version.Questions.Where(question => blocks.Contains(question.FieldId))
            .Select(question => (version.Number, question.FieldId))).ToDictionary(block => block.Number, block => block.FieldId);

        FormRecordSheetColumn[] sheetColumns =
        [
            .. FixedColumns(Shows, withCustomer, texts, timeZoneId),
            .. FormColumns(schema, Shows, texts, blocks),
        ];
        var today = DateOnly.FromDateTime(zones.ConvertToLocal(clock.GetUtcNow().UtcDateTime, timeZoneId));
        return new FormRecordSheet(
            new FormRecordSheetLayout(texts.Get("RecordExport.SheetName"), [.. sheetColumns.Select(column => column.Header)]),
            FormCatalogExportBuilder.FileName(schema.Response.FormName + "-" + FormCatalogValueText.Date(today)),
            [.. sheetColumns.Select(column => column.Cell)],
            blockByVersion);
    }

    // Al quitar el bloque de las columnas visibles, tampoco se multiplican las filas por sus ítems (227).
    internal static Guid[] ItemBlocks(FormRecordSchema schema, ExportFormRecordsRequest request) =>
        request.RowsPer == ExportFormRecordsRequest.RecordRows ? [] :
        [.. schema.Questions.Where(question => question.Type == FormQuestionType.Rows
            && (request.Columns != FormRecordExportColumns.Visible || request.VisibleKeys?.Contains(question.ColumnKey) == true))
            .Select(question => question.FieldId)];

    private static IEnumerable<FormRecordSheetColumn> FormColumns(FormRecordSchema schema, Func<string, bool> shows,
        SheetTexts texts, HashSet<Guid> itemBlocks)
    {
        var children = schema.Questions.Where(question => question.RowsOf is not null).ToLookup(question => question.RowsOf);
        var withItemColumn = false;
        foreach (var question in schema.Questions.Where(question => question.RowsOf is null))
        {
            if (question.Type != FormQuestionType.Rows)
            {
                foreach (var column in QuestionColumns(schema, question, shows, texts)) yield return column;
                continue;
            }

            if (!itemBlocks.Contains(question.FieldId)) continue;
            if (!withItemColumn)
            {
                withItemColumn = true;
                yield return new(texts.Get("RecordExport.Header.Item"), row => ItemCell(row, texts));
            }

            // «Columnas» muestra el bloque como una unidad. Incluirlo trae las preguntas del ítem.
            foreach (var child in children[question.FieldId])
            {
                foreach (var column in QuestionColumns(schema, child, shows, texts, showQuestion: true)) yield return column;
            }
        }
    }

    private static FormRecordCell ItemCell(FormRecordSheetRow row, SheetTexts texts) =>
        row.Item is { } item ? new FormRecordCell(null, Number: item.Position + 1) :
        row.BlockId is null ? texts.NotAsked : FormRecordCell.Blank;

    private IEnumerable<FormRecordSheetColumn> FixedColumns(Func<string, bool> shows, bool withCustomer, SheetTexts texts,
        string timeZoneId)
    {
        yield return new(texts.Get("RecordExport.Header.Number"), row => new FormRecordCell(row.Response.DisplayNumber));
        if (shows(SubmittedAtKey))
        {
            var format = ExcelDateTimeFormat(texts.Profile.Entry.DateTimePattern);
            yield return new(texts.Get("RecordExport.Header.Received"),
                row => new FormRecordCell(null, Timestamp: zones.ConvertToLocal(row.Response.SubmittedAtUtc, timeZoneId), Format: format));
        }

        if (shows(RespondentKey))
            yield return new(texts.Get("RecordExport.Header.Respondent"), row => new FormRecordCell(RespondentName(row.Response.Respondent, texts)));
        if (withCustomer)
            yield return new(texts.Get("RecordExport.Header.Customer"),
                row => row.Response.Respondent.Kind == FormRespondentKind.Contact ? new FormRecordCell(texts.Yes) : texts.NotAsked);
        if (shows(ChannelKey))
            yield return new(texts.Get("RecordExport.Header.Channel"),
                row => new FormRecordCell(FormsTexts.Find("RecordExport.Channel." + row.Response.Channel, texts.Profile)
                    ?? row.Response.Channel));
        yield return new(texts.Get("RecordExport.Header.State"),
            row => row.Response.State is { } state ? new FormRecordCell(texts.Get("RecordExport.State." + state)) : FormRecordCell.Blank);
        if (shows(CompaniesKey))
            yield return new(texts.Get("RecordExport.Header.Companies"),
                row => Joined(row.Response.Companies.Select(company => company.Name)));
    }

    // La pregunta, su valor canónico si es de un catálogo tipado y sus campos sellados; cada uno, si va.
    private static IEnumerable<FormRecordSheetColumn> QuestionColumns(FormRecordSchema schema, FormRecordSchemaQuestion question,
        Func<string, bool> shows, SheetTexts texts, bool showQuestion = false)
    {
        var multiple = question.Type == FormQuestionType.MultiChoice;
        if (showQuestion || shows(question.ColumnKey))
        {
            if (question.Type == FormQuestionType.Location)
            {
                yield return LocationColumn(question, texts, "Latitude", point => point.Latitude);
                yield return LocationColumn(question, texts, "Longitude", point => point.Longitude);
                yield return LocationColumn(question, texts, "Accuracy", point => point.AccuracyMeters);
                yield break;
            }

            var header = question.Currency is { } currency ? $"{question.Label} ({currency})" : question.Label;
            yield return new(header, row => Answer(row, question, texts, value => ValueCell(value, question, texts)));
            if (question.CatalogId is { } catalogId && schema.CatalogsById.TryGetValue(catalogId, out var catalog)
                && catalog.ValueType != FormCatalogValueType.Text)
                yield return new(FormRecordColumnsBuilder.SubcolumnLabel(question.Label, texts.Get("CatalogImport.Header.Value")),
                    row => Answer(row, question, texts, value => CatalogValueCell(value, catalog.ValueType, multiple, texts)));
        }

        foreach (var subcolumn in question.Subcolumns.Where(subcolumn => shows(subcolumn.ColumnKey)
            || (showQuestion && subcolumn.Role != FormCatalogFieldRole.Filter)))
            yield return new(subcolumn.Label, row => Answer(row, question, texts, value => SealedFieldCell(value, subcolumn, multiple, texts)));
    }

    private static FormRecordSheetColumn LocationColumn(FormRecordSchemaQuestion question, SheetTexts texts, string component,
        Func<FormRecordLocationValueResponse, decimal?> select) =>
        new(FormRecordColumnsBuilder.SubcolumnLabel(question.Label, texts.Get("RecordExport.Location." + component)),
            row => Answer(row, question, texts, value => value is FormRecordLocationValueResponse point && select(point) is { } number
                ? new FormRecordCell(null, Number: number, Format: FormCatalogExportBuilder.ExcelNumberFormat(6))
                : FormRecordCell.Blank));

    // «—» si la pregunta no existía en la versión de la respuesta; vacía si quedó sin responder.
    private static FormRecordCell Answer(FormRecordSheetRow row, FormRecordSchemaQuestion question, SheetTexts texts,
        Func<FormRecordValueResponse, FormRecordCell> cell)
    {
        var values = row.Response.Values;
        if (question.RowsOf is { } blockId)
        {
            if (row.BlockId != blockId) return texts.NotAsked;
            if (row.Item is null) return FormRecordCell.Blank;
            values = row.Item.Values;
        }

        return values.TryGetValue(question.FieldId, out var value) ? value switch
        {
            null => FormRecordCell.Blank,
            FormRecordHiddenValueResponse => texts.NotShown,
            _ => cell(value),
        } : texts.NotAsked;
    }

    private static FormRecordCell ValueCell(FormRecordValueResponse value, FormRecordSchemaQuestion question, SheetTexts texts) => value switch
    {
        FormRecordTextValueResponse text => new FormRecordCell(text.Text),
        FormRecordNumberValueResponse number => Typed(number.Number, FormCatalogValueType.DecimalNumber, texts),
        FormRecordMoneyValueResponse money => MoneyCell(money, question.Decimals ?? 0, texts),
        FormRecordDateValueResponse date => date.Date < FormCatalogExportBuilder.FirstExcelDate
            ? new FormRecordCell(FormCatalogValueText.Date(date.Date))
            : new FormRecordCell(null, Date: date.Date, Format: texts.DateFormat),
        FormRecordBoolValueResponse boolean => new FormRecordCell(null, Boolean: boolean.Bool),
        FormRecordChoicesValueResponse choices => Joined(choices.Choices.Select(choice => choice.Label)),
        FormRecordFilesValueResponse files => new FormRecordCell(
            DisplayFormatter.FormatResource("{0}: {1}", texts.Profile, files.Files.Count,
                string.Join(Separator, files.Files.Select(file => file.Name)))),
        _ => FormRecordCell.Blank,
    };

    private static FormRecordCell MoneyCell(FormRecordMoneyValueResponse money, int decimals, SheetTexts texts)
    {
        var cell = Typed(FormCatalogValueText.Number(money.Amount), FormCatalogValueType.DecimalNumber, texts);
        return cell.Number is null ? cell : cell with { Format = FormCatalogExportBuilder.ExcelNumberFormat(decimals) };
    }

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

    private sealed record SheetTexts(CultureProfile Profile, string Yes, string No, string DateFormat, FormRecordCell NotAsked, FormRecordCell NotShown)
    {
        public string Get(string key) => FormsTexts.Get(key, Profile);

        public override string ToString() => nameof(SheetTexts);
    }
}

/// <summary>Una columna de la hoja: su encabezado y cómo se arma su celda en cada fila.</summary>
internal sealed record FormRecordSheetColumn(string Header, Func<FormRecordSheetRow, FormRecordCell> Cell)
{
    public override string ToString() => nameof(FormRecordSheetColumn);
}

internal sealed record FormRecordSheetRow(FormRecordRowResponse Response, Guid? BlockId = null, FormRecordItemResponse? Item = null)
{
    public override string ToString() => nameof(FormRecordSheetRow);
}

/// <summary>La hoja ya decidida: el nombre y los encabezados, el nombre del archivo y las celdas de cada fila, en orden.</summary>
internal sealed class FormRecordSheet(FormRecordSheetLayout layout, string fileName,
    IReadOnlyList<Func<FormRecordSheetRow, FormRecordCell>> cells, IReadOnlyDictionary<int, Guid> blockByVersion)
{
    public FormRecordSheetLayout Layout { get; } = layout;

    public string FileName { get; } = fileName;

    public IReadOnlyList<FormRecordCell> Row(FormRecordRowResponse row) => Cells(new(row));

    public IEnumerable<IReadOnlyList<FormRecordCell>> Rows(FormRecordRowResponse row)
    {
        if (!blockByVersion.TryGetValue(row.VersionNumber, out var blockId))
        {
            yield return Row(row);
            yield break;
        }

        if (row.Values.GetValueOrDefault(blockId) is FormRecordRowsValueResponse { Rows.Count: > 0 } answered)
        {
            foreach (var item in answered.Rows) yield return Cells(new(row, blockId, item));
        }
        else yield return Cells(new(row, blockId));
    }

    private IReadOnlyList<FormRecordCell> Cells(FormRecordSheetRow row) => [.. cells.Select(cell => cell(row))];

    public override string ToString() => nameof(FormRecordSheet);
}
