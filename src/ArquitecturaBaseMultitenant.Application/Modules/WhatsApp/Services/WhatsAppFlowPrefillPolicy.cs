using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed record WhatsAppStoredPrefillValue(Guid FieldId, string Value, Guid? ItemId = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Label { get; init; }

    public override string ToString() => nameof(WhatsAppStoredPrefillValue);
}

internal static class WhatsAppFlowPrefillPolicy
{
    private static readonly JsonSerializerOptions StoredOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions MapOptions = new() { Converters = { new JsonStringEnumConverter() } };

    internal static string DataKey(string screenId) => "prefill_" + screenId;

    internal static IReadOnlyList<WhatsAppStoredPrefillValue> Append(
        WhatsAppFlowBindingRow binding, StructuredFormVersion version,
        IReadOnlyDictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>> catalogOptions,
        IReadOnlyList<StructuredCapturedValue> proposed, string culture, JsonObject data)
    {
        if (!WhatsAppFlowLimits.IsPrefillProfile(binding.Profile) || proposed.Count == 0) return [];
        WhatsAppFlowFieldMap? fieldMap;
        try
        {
            fieldMap = JsonSerializer.Deserialize<WhatsAppFlowFieldMap>(binding.FieldMap, MapOptions);
        }
        catch (JsonException)
        {
            return [];
        }
        if (fieldMap?.Profile != binding.Profile || fieldMap.PrefillScreens is null) return [];

        var questions = version.Questions.ToDictionary(question => question.FieldId);
        var unique = proposed.GroupBy(value => value.FieldId).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());
        var accepted = new List<WhatsAppStoredPrefillValue>();
        foreach (var (screen, fieldIds) in fieldMap.PrefillScreens)
        {
            var values = new JsonObject();
            foreach (var fieldId in fieldIds)
            {
                if (!questions.TryGetValue(fieldId, out var question) || !unique.TryGetValue(fieldId, out var value)) continue;
                if (SealValue(question, value, catalogOptions.GetValueOrDefault(fieldId), culture) is not { } sealedValue) continue;
                values[WhatsAppFlowBuilder.FieldKey(fieldId)] = sealedValue.Wire;
                accepted.Add(new WhatsAppStoredPrefillValue(fieldId, sealedValue.Stored, sealedValue.ItemId) { Label = question.Label });
            }
            if (values.Count != 0) data[DataKey(screen)] = values;
        }
        return accepted;
    }

    internal static IReadOnlyList<WhatsAppStoredPrefillValue> Read(string? encrypted, IPayloadProtector protector, Guid tenantId)
    {
        if (encrypted is null) return [];
        try
        {
            return JsonSerializer.Deserialize<WhatsAppStoredPrefillValue[]>(protector.Unprotect(encrypted, tenantId), StoredOptions) ?? [];
        }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException)
        {
            return [];
        }
    }

    private static PrefillValue? SealValue(StructuredFormQuestion question, StructuredCapturedValue value,
        IReadOnlyList<WhatsAppFlowRuntimeOption>? catalogOptions, string culture)
    {
        if (question.Type == StructuredQuestionType.Number && value.Number is { } number)
            return SealNumber(number, question.Decimals, culture);

        string? scalar = question.Type switch
        {
            StructuredQuestionType.ShortText or StructuredQuestionType.LongText
                when value.Text is { } text && !string.IsNullOrWhiteSpace(text)
                    && text.Length <= (question.MaxLength ?? (question.Type == StructuredQuestionType.ShortText
                        ? StructuredAnswerRules.DefaultShortTextChars : StructuredAnswerRules.DefaultLongTextChars)) => text,
            StructuredQuestionType.Date when value.Date is { } date => VersionWireFormatter.FormatIsoDate(date),
            StructuredQuestionType.YesNo when value.Bool is { } yes => yes ? "true" : "false",
            _ => null,
        };
        if (scalar is not null) return new PrefillValue(scalar, scalar);
        if (question.Type != StructuredQuestionType.Choice || value.Choices is not { Count: 1 }) return null;

        var choice = value.Choices[0];
        if (question.CatalogId is { } catalogId)
        {
            if (choice.CatalogId is { } chosenCatalog && chosenCatalog != catalogId) return null;
            var offered = catalogOptions?.FirstOrDefault(option => option.ItemId == choice.ChoiceId);
            return offered is null ? null : new PrefillValue(offered.Id, offered.Title, choice.ChoiceId);
        }

        var fixedChoice = question.Options.FirstOrDefault(option => option.ChoiceId == choice.ChoiceId);
        return fixedChoice is null ? null : new PrefillValue(choice.ChoiceId.ToString("D"), fixedChoice.Label, choice.ChoiceId);
    }

    private static PrefillValue? SealNumber(decimal number, int? decimals, string culture)
    {
        if (decimal.Round(number, Math.Clamp(decimals ?? 0, 0, 6), MidpointRounding.AwayFromZero) != number) return null;
        var integral = VersionWireFormatter.FormatPlainDecimal(decimal.Truncate(Math.Abs(number)));
        if (integral.Length > StructuredAnswerRules.MaxNumberIntegerDigits) return null;

        var canonical = VersionWireFormatter.FormatPlainDecimal(number);
        var separators = WhatsAppFlowReplyVerifier.ResolveSeparators(culture);
        return new PrefillValue(canonical.Replace('.', separators.DecimalSeparator), canonical);
    }

    private sealed record PrefillValue(string Wire, string Stored, Guid? ItemId = null);
}
