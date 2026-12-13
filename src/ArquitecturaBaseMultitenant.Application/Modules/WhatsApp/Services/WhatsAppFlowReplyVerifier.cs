using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Resultado de verificar el <c>response_json</c> de un <c>interactive.nfm_reply</c> contra el <c>FieldMap</c> sellado (E14, §6.7 y §14).</summary>
internal enum WhatsAppFlowReplyVerifyOutcome
{
    Verified,
    Rejected,
    UnknownProfile,
}

/// <summary>Salida verificada de una respuesta de Flow: valores listos para capturar, código de rechazo o perfil desconocido para otra copia (ADR 0060).</summary>
internal sealed record WhatsAppFlowReplyVerification(
    WhatsAppFlowReplyVerifyOutcome Outcome,
    IReadOnlyList<StructuredCapturedValue>? Values = null,
    string? ErrorCode = null,
    Guid? ErrorFieldId = null,
    string? ErrorFieldLabel = null,
    IReadOnlyList<WhatsAppFlowFileReference>? Files = null,
    int? MaxFileBytes = null)
{
    public StructuredCapturedRows? Rows { get; init; }
    public IReadOnlySet<Guid> InvalidFieldIds { get; init; } = FrozenSet<Guid>.Empty;

    public static WhatsAppFlowReplyVerification Verified(IReadOnlyList<StructuredCapturedValue> values,
        IReadOnlyList<WhatsAppFlowFileReference>? files, int? maxFileBytes) =>
        new(WhatsAppFlowReplyVerifyOutcome.Verified, Values: values, Files: files, MaxFileBytes: maxFileBytes);

    public static WhatsAppFlowReplyVerification Rejected(string errorCode, Guid? fieldId = null, string? fieldLabel = null) =>
        new(WhatsAppFlowReplyVerifyOutcome.Rejected, ErrorCode: errorCode, ErrorFieldId: fieldId, ErrorFieldLabel: fieldLabel);

    public static WhatsAppFlowReplyVerification Unknown() =>
        new(WhatsAppFlowReplyVerifyOutcome.UnknownProfile);

    public override string ToString() => nameof(WhatsAppFlowReplyVerification);
}

/// <summary>
/// Verifica el <c>response_json</c> de un <c>interactive.nfm_reply</c> contra el perfil y el <c>FieldMap</c> sellados del vínculo y contra
/// la oferta cifrada de la sesión (E14, §6.7, §6b.3, §14, T9, T18, O30 y decisión 207), sin registrar nunca el <c>flow_token</c> ni valores.
/// </summary>
internal static partial class WhatsAppFlowReplyVerifier
{
    internal const string OversizeSentinelProperty = "__oversize";
    private const string FlowTokenProperty = "flow_token";
    private const int MaxJsonDepth = 4;
    private const int MaxJsonProperties = 50;

    private static readonly JsonSerializerOptions FieldMapJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly JsonSerializerOptions OfferJsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Extrae el <c>flow_token</c> del <c>response_json</c> e indica si supera el presupuesto de 16 KiB o viene marcado como sobredimensionado
    /// desde el lector del webhook. Nunca lanza ante JSON malformado.
    /// </summary>
    public static bool TryExtractFlowToken(string? rawJson, out string? flowToken, out bool isOversize)
    {
        flowToken = null;
        isOversize = false;
        if (string.IsNullOrWhiteSpace(rawJson)) return false;

        if (Encoding.UTF8.GetByteCount(rawJson) > WhatsAppFlowLimits.MaxResponseBytes)
        {
            isOversize = true;
        }

        try
        {
            using var doc = JsonDocument.Parse(rawJson, new JsonDocumentOptions { MaxDepth = 8 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;

            if (doc.RootElement.TryGetProperty(OversizeSentinelProperty, out var oversizeProp)
                && oversizeProp.ValueKind == JsonValueKind.True)
            {
                isOversize = true;
            }

            if (doc.RootElement.TryGetProperty(FlowTokenProperty, out var tokenProp)
                && tokenProp.ValueKind == JsonValueKind.String)
            {
                var candidate = tokenProp.GetString()?.Trim();
                if (candidate is { Length: > 0 and <= WhatsAppFlowLimits.FlowTokenMaxLength })
                {
                    flowToken = candidate;
                    return true;
                }
            }
        }
        catch (JsonException)
        {
            return false;
        }

        return false;
    }

    public static WhatsAppFlowReplyVerification Verify(
        string? rawJson,
        string bindingProfile,
        string fieldMapJson,
        string culture,
        string? offerJson,
        Guid? verifiedRetainedDocumentFieldId = null)
    {
        if (!WhatsAppFlowLimits.IsLogicProfile(bindingProfile)
            && bindingProfile is not (WhatsAppFlowLimits.PreviousProfile or WhatsAppFlowLimits.Profile))
        {
            return WhatsAppFlowReplyVerification.Unknown();
        }

        if (!TryReadFieldMap(fieldMapJson, bindingProfile, out var fieldMap))
        {
            return WhatsAppFlowReplyVerification.Unknown();
        }

        var logic = WhatsAppFlowLimits.IsPrefillProfile(bindingProfile)
            ? fieldMap.HasLogic == true
            : WhatsAppFlowLimits.IsLogicProfile(bindingProfile);

        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return WhatsAppFlowReplyVerification.Rejected(StructuredAnswerRules.InvalidResponseCode);
        }

        var logicFields = logic ? ReadLogicFields(fieldMap) : null;
        if (logic && logicFields is null) return WhatsAppFlowReplyVerification.Unknown();
        var budget = fieldMap.MaxFileBytes is not null || (logic && fieldMap.Rows is not null)
            ? WhatsAppFlowLimits.MaxResponseBytesWithFiles : WhatsAppFlowLimits.MaxResponseBytes;
        if (Encoding.UTF8.GetByteCount(rawJson) > budget)
        {
            return WhatsAppFlowReplyVerification.Rejected(WhatsAppErrors.FlowResponseTooLargeCode);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawJson, new JsonDocumentOptions { MaxDepth = MaxJsonDepth + 2 });
        }
        catch (JsonException)
        {
            return WhatsAppFlowReplyVerification.Rejected(StructuredAnswerRules.InvalidResponseCode);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return WhatsAppFlowReplyVerification.Rejected(StructuredAnswerRules.InvalidResponseCode);
            }

            if (root.TryGetProperty(OversizeSentinelProperty, out var oversizeFlag) && oversizeFlag.ValueKind == JsonValueKind.True)
            {
                return WhatsAppFlowReplyVerification.Rejected(WhatsAppErrors.FlowResponseTooLargeCode);
            }

            var maxProperties = logic ? WhatsAppFlowLimits.MaxLogicResponseFields : MaxJsonProperties;
            if (!InspectObjectLimits(root, currentDepth: 1, out var propCount) || propCount > maxProperties)
            {
                return WhatsAppFlowReplyVerification.Rejected(StructuredAnswerRules.InvalidResponseCode);
            }

            if (!TryLoadOfferMap(offerJson, out var offerMap))
            {
                return WhatsAppFlowReplyVerification.Rejected(StructuredAnswerRules.InvalidResponseCode);
            }

            // Sólo la sesión validada por el servidor puede compensar el archivo que Meta omite.
            var retained = bindingProfile == WhatsAppFlowLimits.DocumentProfile
                && verifiedRetainedDocumentFieldId == fieldMap.RetainedDocumentFieldId ? verifiedRetainedDocumentFieldId : null;
            if (logicFields is not null) return VerifyLogic(root, fieldMap, logicFields, culture, offerMap, retained);

            var knownKeys = fieldMap.Fields.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject())
            {
                if (property.Name is FlowTokenProperty or "version" or "screen") continue;
                if (!knownKeys.Contains(property.Name))
                {
                    return WhatsAppFlowReplyVerification.Rejected(StructuredAnswerRules.InvalidResponseCode);
                }
            }

            var captured = new List<StructuredCapturedValue>(fieldMap.Fields.Count);
            var files = fieldMap.MaxFileBytes is not null ? new List<WhatsAppFlowFileReference>() : null;
            foreach (var entry in fieldMap.Fields)
            {
                var hasProperty = root.TryGetProperty(entry.Key, out var rawValue);
                var fieldError = StructuredAnswerRules.IsFileType(entry.Type)
                    ? VerifyFileField(entry, hasProperty ? rawValue : null, files!, retained == entry.FieldId)
                    : VerifyField(entry, hasProperty ? rawValue : null, culture, offerMap, captured);
                if (fieldError is not null)
                {
                    return fieldError;
                }
            }

            return WhatsAppFlowReplyVerification.Verified(captured, files, fieldMap.MaxFileBytes);
        }
    }

    private static WhatsAppFlowReplyVerification? VerifyField(
        WhatsAppFlowFieldEntry entry,
        JsonElement? rawValue,
        string culture,
        Dictionary<Guid, Dictionary<string, WhatsAppStoredOfferedOption>> offerMap,
        List<StructuredCapturedValue> captured)
    {
        return entry.Type switch
        {
            StructuredQuestionType.ShortText or StructuredQuestionType.LongText => VerifyTextField(entry, rawValue, captured),
            StructuredQuestionType.Email => VerifyEmailField(entry, rawValue, captured),
            StructuredQuestionType.Number => VerifyNumberField(entry, rawValue, culture, captured),
            StructuredQuestionType.Date => VerifyDateField(entry, rawValue, captured),
            StructuredQuestionType.YesNo => VerifyYesNoField(entry, rawValue, captured),
            StructuredQuestionType.Choice => VerifyChoiceField(entry, rawValue, offerMap, captured),
            StructuredQuestionType.MultiChoice => VerifyMultiChoiceField(entry, rawValue, offerMap, captured),
            _ => WhatsAppFlowReplyVerification.Unknown(),
        };
    }

    private static WhatsAppFlowReplyVerification? VerifyEmailField(WhatsAppFlowFieldEntry entry, JsonElement? rawValue,
        List<StructuredCapturedValue> captured)
    {
        if (!TryReadStringField(entry, rawValue, trim: true, out var text, out var failure))
            return failure is null ? null : FailField(EmailErrors.InvalidCode, entry);
        var email = Email.Create(text);
        if (email.IsFailure) return FailField(EmailErrors.InvalidCode, entry);

        captured.Add(new StructuredCapturedValue(entry.FieldId) { Email = email.Value });
        return null;
    }

    private static WhatsAppFlowReplyVerification? VerifyTextField(
        WhatsAppFlowFieldEntry entry,
        JsonElement? rawValue,
        List<StructuredCapturedValue> captured)
    {
        if (!TryReadStringField(entry, rawValue, trim: false, out var raw, out var failure))
        {
            return failure;
        }

        if (raw!.Contains('\0', StringComparison.Ordinal))
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        var cleaned = TextNormalizer.Clean(raw);
        if (cleaned is null)
        {
            return entry.Required ? FailField(StructuredAnswerRules.InvalidResponseCode, entry) : null;
        }

        var defaultMax = entry.Type == StructuredQuestionType.ShortText
            ? StructuredAnswerRules.DefaultShortTextChars
            : StructuredAnswerRules.DefaultLongTextChars;
        var maxChars = entry.MaxLength ?? defaultMax;
        if (cleaned.Length > maxChars)
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        captured.Add(new StructuredCapturedValue(entry.FieldId, Text: cleaned));
        return null;
    }

    private static WhatsAppFlowReplyVerification? VerifyNumberField(
        WhatsAppFlowFieldEntry entry,
        JsonElement? rawValue,
        string culture,
        List<StructuredCapturedValue> captured)
    {
        if (!TryReadStringField(entry, rawValue, trim: true, out var text, out var failure))
        {
            return failure;
        }

        if (text!.Length > WhatsAppFlowLimits.MaxNumberChars)
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        var match = FlowNumberRegex().Match(text);
        if (!match.Success)
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        var negative = match.Groups["sign"].Success;
        var intDigits = match.Groups["int"].Value;
        var sepGroup = match.Groups["sep"];
        var fracDigits = match.Groups["frac"].Value;

        if (sepGroup.Success)
        {
            var (_, groupSep) = ResolveSeparators(culture);
            var sep = sepGroup.Value[0];
            // Decisión 207, T9 y O30: en el idioma de la sesión, 1..3 dígitos no cero seguidos del separador de miles y exactamente
            // 3 dígitos se leen distinto con y sin miles («1.500» o «125.500» en es, «1,500» en en).
            if (sep == groupSep && fracDigits.Length == 3 && intDigits != "0" && intDigits.Length <= 3)
            {
                return FailField(WhatsAppErrors.FlowNumberAmbiguousCode, entry);
            }
        }

        var significantIntDigits = intDigits.TrimStart('0');
        if (significantIntDigits.Length > StructuredAnswerRules.MaxNumberIntegerDigits)
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        var allowedDecimals = Math.Clamp(entry.Decimals ?? 0, 0, 6);
        var trimmedFrac = fracDigits.TrimEnd('0');
        if (trimmedFrac.Length > allowedDecimals)
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        var canonical = (negative ? "-" : string.Empty) + intDigits + (trimmedFrac.Length > 0 ? "." + trimmedFrac : string.Empty);
        if (!decimal.TryParse(canonical, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        if (parsed == 0m) parsed = 0m;
        captured.Add(new StructuredCapturedValue(entry.FieldId, Number: parsed));
        return null;
    }

    private static WhatsAppFlowReplyVerification? VerifyDateField(
        WhatsAppFlowFieldEntry entry,
        JsonElement? rawValue,
        List<StructuredCapturedValue> captured)
    {
        if (!TryReadStringField(entry, rawValue, trim: true, out var text, out var failure))
        {
            return failure;
        }

        if (!DateOnly.TryParseExact(text!, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        captured.Add(new StructuredCapturedValue(entry.FieldId, Date: date));
        return null;
    }

    private static WhatsAppFlowReplyVerification? VerifyYesNoField(
        WhatsAppFlowFieldEntry entry,
        JsonElement? rawValue,
        List<StructuredCapturedValue> captured)
    {
        if (rawValue is null || rawValue.Value.ValueKind == JsonValueKind.Null
            || (rawValue.Value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(rawValue.Value.GetString())))
        {
            return entry.Required ? FailField(StructuredAnswerRules.InvalidResponseCode, entry) : null;
        }

        if (ReadYesNo(rawValue.Value) is not { } parsed)
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);

        captured.Add(new StructuredCapturedValue(entry.FieldId, Bool: parsed));
        return null;
    }

    private static bool? ReadYesNo(JsonElement rawValue) => rawValue.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => rawValue.GetString()?.Trim() switch { "true" => true, "false" => false, _ => null },
        _ => null,
    };

    private static WhatsAppFlowReplyVerification? VerifyChoiceField(
        WhatsAppFlowFieldEntry entry,
        JsonElement? rawValue,
        Dictionary<Guid, Dictionary<string, WhatsAppStoredOfferedOption>> offerMap,
        List<StructuredCapturedValue> captured)
    {
        if (!TryReadStringField(entry, rawValue, trim: true, out var selected, out var failure))
        {
            return failure;
        }

        var resolved = ResolveOption(entry, selected!, offerMap, out var chosen);
        if (resolved is not null) return resolved;

        captured.Add(new StructuredCapturedValue(entry.FieldId, Choices: [chosen!]));
        return null;
    }

    private static bool TryReadStringField(
        WhatsAppFlowFieldEntry entry,
        JsonElement? rawValue,
        bool trim,
        out string? value,
        out WhatsAppFlowReplyVerification? failure)
    {
        value = null;
        failure = null;
        if (rawValue is null || rawValue.Value.ValueKind == JsonValueKind.Null)
        {
            failure = entry.Required ? FailField(StructuredAnswerRules.InvalidResponseCode, entry) : null;
            return false;
        }

        if (rawValue.Value.ValueKind != JsonValueKind.String)
        {
            failure = FailField(StructuredAnswerRules.InvalidResponseCode, entry);
            return false;
        }

        var raw = rawValue.Value.GetString()!;
        var normalized = trim ? raw.Trim() : raw;
        if (normalized.Length == 0)
        {
            failure = entry.Required ? FailField(StructuredAnswerRules.InvalidResponseCode, entry) : null;
            return false;
        }

        value = normalized;
        return true;
    }

    private static WhatsAppFlowReplyVerification? VerifyMultiChoiceField(
        WhatsAppFlowFieldEntry entry,
        JsonElement? rawValue,
        Dictionary<Guid, Dictionary<string, WhatsAppStoredOfferedOption>> offerMap,
        List<StructuredCapturedValue> captured)
    {
        var min = Math.Max(0, entry.MinSelections ?? (entry.Required ? 1 : 0));
        var max = Math.Clamp(entry.MaxSelections ?? WhatsAppFlowLimits.MaxMultiChoiceOptions, 1, WhatsAppFlowLimits.MaxMultiChoiceOptions);

        if (rawValue is null || rawValue.Value.ValueKind == JsonValueKind.Null)
        {
            return min > 0 ? FailField(StructuredAnswerRules.InvalidResponseCode, entry) : null;
        }

        if (rawValue.Value.ValueKind != JsonValueKind.Array)
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        var count = rawValue.Value.GetArrayLength();
        if (count == 0)
        {
            return min > 0 ? FailField(StructuredAnswerRules.InvalidResponseCode, entry) : null;
        }

        if (count < min || count > max || count > WhatsAppFlowLimits.MaxMultiChoiceOptions)
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var chosenList = new List<StructuredChosenOption>(count);
        foreach (var item in rawValue.Value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
            }

            var selected = item.GetString()!.Trim();
            if (selected.Length == 0 || !seen.Add(selected))
            {
                return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
            }

            var resolved = ResolveOption(entry, selected, offerMap, out var chosen);
            if (resolved is not null) return resolved;
            chosenList.Add(chosen!);
        }

        captured.Add(new StructuredCapturedValue(entry.FieldId, Choices: chosenList));
        return null;
    }

    private static WhatsAppFlowReplyVerification? ResolveOption(
        WhatsAppFlowFieldEntry entry,
        string selected,
        Dictionary<Guid, Dictionary<string, WhatsAppStoredOfferedOption>> offerMap,
        out StructuredChosenOption? chosen)
    {
        chosen = null;
        if (entry.CatalogId is not null)
        {
            if (!offerMap.TryGetValue(entry.FieldId, out var fieldOffers)
                || !fieldOffers.TryGetValue(selected, out var offered))
            {
                return FailField(WhatsAppErrors.FlowOptionNotOfferedCode, entry);
            }

            chosen = new StructuredChosenOption(
                offered.ItemId,
                offered.Text,
                offered.CatalogId,
                offered.Code,
                offered.Detail,
                offered.Value);
            return null;
        }

        if (entry.Options is null
            || !entry.Options.TryGetValue(selected, out var label)
            || !Guid.TryParse(selected, out var choiceId)
            || choiceId == Guid.Empty)
        {
            return FailField(StructuredAnswerRules.InvalidResponseCode, entry);
        }

        chosen = new StructuredChosenOption(choiceId, label);
        return null;
    }

    private static WhatsAppFlowReplyVerification FailField(string errorCode, WhatsAppFlowFieldEntry entry) =>
        WhatsAppFlowReplyVerification.Rejected(errorCode, entry.FieldId, entry.Label);

    internal static (char DecimalSeparator, char GroupSeparator) ResolveSeparators(string? culture)
    {
        if (!string.IsNullOrWhiteSpace(culture))
        {
            var trimmed = culture.Trim();
            if (trimmed.StartsWith("es", StringComparison.OrdinalIgnoreCase)) return (',', '.');
            if (trimmed.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return ('.', ',');
            try
            {
                var info = CultureInfo.GetCultureInfo(trimmed);
                if (info.NumberFormat.NumberDecimalSeparator == ",") return (',', '.');
            }
            catch (CultureNotFoundException)
            {
                // Continúa con español por defecto.
            }
        }

        return (',', '.');
    }

    private static bool TryReadFieldMap(string fieldMapJson, string bindingProfile, out WhatsAppFlowFieldMap fieldMap)
    {
        fieldMap = null!;
        if (string.IsNullOrWhiteSpace(fieldMapJson)) return false;

        try
        {
            var parsed = JsonSerializer.Deserialize<WhatsAppFlowFieldMap>(fieldMapJson, FieldMapJsonOptions);
            if (parsed is null
                || !string.Equals(parsed.Profile, bindingProfile, StringComparison.Ordinal)
                || parsed.Fields is null)
            {
                return false;
            }

            var totalFiles = 0L;
            foreach (var field in parsed.Fields)
            {
                if (field is null
                    || string.IsNullOrWhiteSpace(field.Key)
                    || field.FieldId == Guid.Empty
                    || !Enum.IsDefined(field.Type)
                    || field.Type == StructuredQuestionType.Email
                        && bindingProfile != WhatsAppFlowLimits.EmailProfile && !WhatsAppFlowLimits.IsPrefillProfile(bindingProfile))
                {
                    return false;
                }

                if (!StructuredAnswerRules.IsFileType(field.Type)) continue;
                if (!StructuredAnswerRules.AreValidFileCounts(field.MinFiles, field.MaxFiles, field.Required)) return false;
                totalFiles += field.MaxFiles!.Value;
            }

            if (totalFiles > 0)
            {
                if (bindingProfile == WhatsAppFlowLimits.PreviousProfile || totalFiles > StructuredAnswerRules.MaxFilesPerResponse
                    || parsed.MaxFileBytes is not int bytes || !WhatsAppFlowLimits.IsValidPickerFileSize(bytes)) return false;
            }
            else if (parsed.MaxFileBytes is not null)
            {
                return false;
            }

            fieldMap = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryLoadOfferMap(
        string? offerJson,
        out Dictionary<Guid, Dictionary<string, WhatsAppStoredOfferedOption>> map)
    {
        map = [];
        if (string.IsNullOrWhiteSpace(offerJson)) return true;

        try
        {
            var list = JsonSerializer.Deserialize<List<WhatsAppStoredFieldOffer>>(offerJson, OfferJsonOptions);
            if (list is null) return false;
            foreach (var fieldOffer in list)
            {
                if (fieldOffer?.Options is null) continue;
                var byLocalId = new Dictionary<string, WhatsAppStoredOfferedOption>(StringComparer.Ordinal);
                foreach (var option in fieldOffer.Options)
                {
                    if (option is not null && !string.IsNullOrWhiteSpace(option.LocalId))
                    {
                        byLocalId[option.LocalId] = option;
                    }
                }
                map[fieldOffer.FieldId] = byLocalId;
            }
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool InspectObjectLimits(JsonElement element, int currentDepth, out int rootProperties)
    {
        rootProperties = 0;
        if (currentDepth > MaxJsonDepth) return false;

        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (currentDepth == 1) rootProperties++;
                if (!InspectObjectLimits(property.Value, currentDepth + 1, out _)) return false;
            }
            return true;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (!InspectObjectLimits(item, currentDepth + 1, out _)) return false;
            }
        }

        return true;
    }

    [GeneratedRegex(@"^(?<sign>-)?(?<int>0|[1-9][0-9]*)(?:(?<sep>[.,])(?<frac>[0-9]+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex FlowNumberRegex();
}
