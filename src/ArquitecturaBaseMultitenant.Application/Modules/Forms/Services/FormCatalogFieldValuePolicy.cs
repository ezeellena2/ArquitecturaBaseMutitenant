using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Lee y valida el valor de un campo de un catálogo a mano (E13), sin escribir. La regla de cada tipo es una sola,
/// <see cref="FormCatalogField.Check"/>; acá se suma lo que depende del pedido:
/// <list type="bullet">
/// <item>lo que escribe una persona (una celda, o el texto guardado que cambia de tipo) se lee con la cultura del pedido, como el
/// valor de la E12 (C9): lo que se lee de dos formas, como «1.500» en español, no se lee;</item>
/// <item>lo que se ve de un valor guardado, también el número y la fecha canónicos de un catálogo tipado y de los límites de un campo,
/// en la cultura del pedido (<see cref="NumberOrDateText"/>, la única pieza que los convierte);</item>
/// <item>el mensaje de un valor que no sirve: el de su tipo, como en la E12, o su largo o su rango, en la cultura del pedido.</item>
/// </list>
/// Si un valor de «De un catálogo» es una opción activa de su fuente lo decide <see cref="FormCatalogFieldOptionPolicy"/>, y que un
/// valor único no se repita, quien guarda, con todas las opciones activas.
/// </summary>
internal sealed class FormCatalogFieldValuePolicy(DisplayFormatter formatter)
{
    /// <summary>La cultura del pedido, una vez por pedido: con ella se lee lo que escribe una persona y se arma el mensaje.</summary>
    public Task<DisplayFormatContext> CultureAsync(CancellationToken ct) =>
        formatter.CreateForCurrentCultureAsync(TimeZoneInfo.Utc.Id, ct);

    /// <summary>La cultura explícita de un destinatario o, si es vacía, la del pedido en curso.</summary>
    public Task<DisplayFormatContext> CultureAsync(string? cultureName, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(cultureName)
            ? CultureAsync(ct)
            : formatter.CreateAsync(cultureName, TimeZoneInfo.Utc.Id, ct);

    /// <summary>
    /// Lo que escribió una persona, leído con la cultura del pedido: el número y la fecha como en la E12 (también su texto canónico),
    /// sí o no con las palabras de la cultura o <c>true</c> y <c>false</c>, y una fuente por la identidad de su opción. En un texto
    /// queda lo escrito, también <c>""</c>; en los demás, un texto en blanco no es un valor.
    /// </summary>
    public static FormCatalogFieldValue Read(FormCatalogField field, string text, DisplayFormatContext culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return Read(field, text, culture.Profile);
    }

    /// <summary>Lo mismo con el perfil de la cultura ya cargado: el de quien lee un archivo (B7).</summary>
    public static FormCatalogFieldValue Read(FormCatalogField field, string text, CultureProfile culture)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(culture);
        var trimmed = text.Trim();
        if (field.Type == FormCatalogFieldType.Text) return field.Check(JsonSerializer.SerializeToElement(trimmed));
        if (trimmed.Length == 0) return FormCatalogFieldValue.Empty;

        switch (field.Type)
        {
            case FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber or FormCatalogFieldType.Date:
                var read = FormCatalogFileResolver.ReadValue(trimmed, ValueTypeOf(field.Type), culture.Entry);
                if (read.Canonical is { } canonical) return field.Check(JsonSerializer.SerializeToElement(canonical));
                return FormCatalogFieldValue.Failed(read.ErrorCode == FormCatalogImportErrors.ValueAmbiguousCode
                    ? FormCatalogFieldValueIssue.Ambiguous : FormCatalogFieldValueIssue.Invalid);
            case FormCatalogFieldType.YesNo:
                return YesOrNo(trimmed, culture) is { } yes ? field.Check(JsonSerializer.SerializeToElement(yes))
                    : FormCatalogFieldValue.Failed(FormCatalogFieldValueIssue.Invalid);
            default:
                return field.Check(JsonSerializer.SerializeToElement(trimmed));
        }
    }

    /// <summary>
    /// El texto que se ve de un valor canónico, en la cultura del pedido: el número con sus miles y sus decimales, la fecha con su
    /// patrón, «Sí» o «No», el texto y, en «De un catálogo», el de su opción, que da <paramref name="optionText"/> también si está
    /// dada de baja. <c>null</c> si no se puede leer.
    /// </summary>
    public string? TextOf(FormCatalogField field, JsonElement value, DisplayFormatContext culture, Func<Guid, string?> optionText)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(optionText);
        switch (field.Type)
        {
            case FormCatalogFieldType.Text when value.ValueKind == JsonValueKind.String:
                return value.GetString();
            case FormCatalogFieldType.YesNo when value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                return YesOrNoText(value.GetBoolean(), culture);
            case FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber or FormCatalogFieldType.Date
                when value.ValueKind == JsonValueKind.String:
                return NumberOrDateText(value.GetString()!, ValueTypeOf(field.Type), culture);
            case FormCatalogFieldType.Catalog when FormCatalogFieldValues.OptionIdOf(value) is { } optionId:
                return optionText(optionId);
            default:
                return null;
        }
    }

    /// <summary>
    /// Un número o una fecha canónicos (C6) como se leen en la cultura del pedido: el número con sus miles y los decimales que trae, y
    /// la fecha con su patrón. Es la única conversión: la usan el valor de un campo, sus límites en un mensaje y el valor de un catálogo
    /// tipado en WhatsApp, así el título, su aviso y el mensaje dicen lo mismo. <c>null</c> si no es de ese tipo o no se puede leer.
    /// </summary>
    public string? NumberOrDateText(string canonical, FormCatalogValueType type, DisplayFormatContext culture)
    {
        ArgumentNullException.ThrowIfNull(canonical);
        ArgumentNullException.ThrowIfNull(culture);
        if (type == FormCatalogValueType.Date)
            return FormCatalogValueText.TryParseDate(canonical, out var date) ? formatter.FormatDate(date, culture) : null;
        if (type is not (FormCatalogValueType.WholeNumber or FormCatalogValueType.DecimalNumber)
            || !decimal.TryParse(canonical, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            return null;
        var point = canonical.IndexOf('.', StringComparison.Ordinal);
        return formatter.FormatDecimal(number, point < 0 ? 0 : canonical.Length - point - 1, culture);
    }

    /// <summary>«Sí» o «No» en la cultura del pedido: lo que se ve, y se vuelve a leer, de un valor sí/no.</summary>
    public string YesOrNoText(bool value, DisplayFormatContext culture) => formatter.FormatBoolean(value, culture);

    /// <summary>
    /// <see cref="FormCatalogErrors.FieldValueInvalid"/> de la opción <paramref name="index"/>, con su mensaje: el largo o el rango,
    /// armados en la cultura del pedido; lo que se lee de dos formas, como en la E12; y si no es de su tipo, qué escribir en un
    /// número o una fecha, como en la E12, o el texto del campo. Un rango con un solo límite dice el texto del campo.
    /// </summary>
    public Error ErrorOf(int index, FormCatalogField field, FormCatalogFieldValueIssue issue, DisplayFormatContext culture)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(culture);
        var message = issue switch
        {
            FormCatalogFieldValueIssue.Length => FormsTexts.Get(FormCatalogErrors.FieldValueInvalidCode + ".Length", culture.Profile)
                .Replace("{n}", formatter.FormatDecimal(field.MaxLength ?? FormsTextLimits.FieldTextLength, 0, culture), StringComparison.Ordinal),
            FormCatalogFieldValueIssue.Range when field.Min is { } min && field.Max is { } max =>
                FormsTexts.Get(FormCatalogErrors.FieldValueInvalidCode + ".Range", culture.Profile)
                    .Replace("{min}", Limit(field, min, culture), StringComparison.Ordinal)
                    .Replace("{max}", Limit(field, max, culture), StringComparison.Ordinal),
            FormCatalogFieldValueIssue.Ambiguous => FormCatalogImportErrors.ValueAmbiguousCode,
            FormCatalogFieldValueIssue.Invalid when field.Type == FormCatalogFieldType.WholeNumber => FormCatalogErrors.ValueInvalidCode + "." + FormCatalogValueType.WholeNumber,
            FormCatalogFieldValueIssue.Invalid when field.Type == FormCatalogFieldType.DecimalNumber => FormCatalogErrors.ValueInvalidCode + "." + FormCatalogValueType.DecimalNumber,
            FormCatalogFieldValueIssue.Invalid when field.Type == FormCatalogFieldType.Date => FormCatalogErrors.ValueInvalidCode + "." + FormCatalogValueType.Date,
            _ => FormCatalogErrors.FieldValueInvalidCode,
        };
        return FormCatalogErrors.FieldValueInvalid(index, field.Id, message);
    }

    /// <summary>
    /// <see cref="FormCatalogErrors.FieldValueDuplicate"/> de la opción <paramref name="index"/>: «Ya lo tiene la opción {n}», con el
    /// número de la otra (su posición más uno) en la cultura del pedido.
    /// </summary>
    public Error DuplicateErrorOf(int index, FormCatalogField field, int optionNumber, DisplayFormatContext culture)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(culture);
        var message = FormsTexts.Get(FormCatalogErrors.FieldValueDuplicateCode + ".Option", culture.Profile)
            .Replace("{n}", formatter.FormatDecimal(optionNumber, 0, culture), StringComparison.Ordinal);
        return FormCatalogErrors.FieldValueDuplicate(index, field.Id, message);
    }

    /// <summary>
    /// <see cref="FormCatalogErrors.FieldRemovalNotConfirmed"/> del campo <paramref name="index"/>: «Confirmá que se quitan sus {count}
    /// valores.», o el de un solo valor, con la cantidad en la cultura del pedido.
    /// </summary>
    public Error RemovalErrorOf(int index, int count, DisplayFormatContext culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        const string code = FormCatalogErrors.FieldRemovalNotConfirmedCode;
        var message = FormsTexts.Get(count == 1 ? code + ".Singular" : code + ".Plural", culture.Profile)
            .Replace("{count}", formatter.FormatDecimal(count, 0, culture), StringComparison.Ordinal);
        return FormCatalogErrors.FieldRemovalNotConfirmed(index, message);
    }

    /// <summary>
    /// <see cref="FormCatalogErrors.FieldKeyDuplicate"/>: «Ya la usa «{name}».», con el nombre del otro campo, en la cultura del pedido.
    /// </summary>
    public static string KeyTakenBy(string otherName, DisplayFormatContext culture)
    {
        ArgumentNullException.ThrowIfNull(otherName);
        ArgumentNullException.ThrowIfNull(culture);
        return FormsTexts.Get(FormCatalogErrors.FieldKeyDuplicateCode + ".Named", culture.Profile).Replace("{name}", otherName, StringComparison.Ordinal);
    }

    /// <summary>Un límite canónico como se lee en la cultura: el número con sus miles y sus decimales, y la fecha con su patrón.</summary>
    private string Limit(FormCatalogField field, string canonical, DisplayFormatContext culture) =>
        NumberOrDateText(canonical, ValueTypeOf(field.Type), culture) ?? canonical;

    /// <summary>El tipo de valor de un campo de número o de fecha, el mismo que el de un catálogo tipado; texto en los demás.</summary>
    private static FormCatalogValueType ValueTypeOf(FormCatalogFieldType type) => type switch
    {
        FormCatalogFieldType.WholeNumber => FormCatalogValueType.WholeNumber,
        FormCatalogFieldType.DecimalNumber => FormCatalogValueType.DecimalNumber,
        FormCatalogFieldType.Date => FormCatalogValueType.Date,
        _ => FormCatalogValueType.Text,
    };

    /// <summary>Sí o no con las palabras de la cultura, sin mirar mayúsculas ni acentos («si» es «Sí»), o su forma canónica.</summary>
    private static bool? YesOrNo(string text, CultureProfile profile)
    {
        bool Is(string word) => profile.Culture.CompareInfo.Compare(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0;
        if (Is(FormattingTexts.Get("Boolean.True", profile)) || Is(bool.TrueString)) return true;
        if (Is(FormattingTexts.Get("Boolean.False", profile)) || Is(bool.FalseString)) return false;
        return null;
    }
}
