using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Compone el enlace interactivo de la vista oficial de un Flow de Meta (E14, B7, §6.5, §14 y §16): exige host <c>business.facebook.com</c>,
/// quita <c>debug</c>, suma <c>interactive=true</c>, <c>flow_action=navigate</c> y <c>flow_action_payload</c> sobre la primera pantalla con
/// cada <c>%</c> del JSON como <c>\u0025</c> (Meta decodifica dos veces), y recorta cada lista de ejemplo para no superar <c>6000</c>
/// caracteres escapados.
/// </summary>
public static class WhatsAppFlowPreviewLinkBuilder
{
    public const int MaxEscapedUrlLength = 6000;
    public const int MaxSampleOptionsPerQuestion = 20;
    public const string AllowedPreviewHost = "business.facebook.com";

    private static readonly JsonSerializerOptions CompactJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static bool TryParseMetaPreviewUri(string? rawUrl, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var parsed)) return false;
        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!parsed.IsDefaultPort || !string.IsNullOrEmpty(parsed.UserInfo)) return false;
        if (!string.Equals(parsed.Host, AllowedPreviewHost, StringComparison.OrdinalIgnoreCase)) return false;

        uri = parsed;
        return true;
    }

    public static string? Build(
        string? rawPreviewUrl,
        StructuredFormVersion? version,
        string? fieldMapJson,
        string culture,
        IReadOnlyDictionary<Guid, IReadOnlyList<StructuredSampleOption>>? samples)
    {
        if (!TryParseMetaPreviewUri(rawPreviewUrl, out var baseUri)) return null;

        var effectiveVersion = version ?? ReconstructVersionFromFieldMap(fieldMapJson);
        var preservedQuery = ExtractPreservedQueryPairs(baseUri.Query);
        var basePrefix = $"https://{AllowedPreviewHost}{baseUri.AbsolutePath}?";

        if (effectiveVersion is null)
        {
            var minimal = FormatUrl(basePrefix, preservedQuery, BuildPayloadJson(runtimeData: null));
            return minimal.Length <= MaxEscapedUrlLength ? minimal : null;
        }

        var maxSamples = ResolveInitialSampleCap(effectiveVersion, samples);
        for (var cap = maxSamples; cap >= 0; cap--)
        {
            var runtimeOptions = BuildCappedRuntimeOptions(effectiveVersion, samples, cap);
            var runtimeData = WhatsAppFlowBuilder.BuildRuntimeData(effectiveVersion, culture, runtimeOptions);
            var candidate = FormatUrl(basePrefix, preservedQuery, BuildPayloadJson(runtimeData));
            if (candidate.Length <= MaxEscapedUrlLength) return candidate;
        }

        var withoutData = FormatUrl(basePrefix, preservedQuery, BuildPayloadJson(runtimeData: null));
        return withoutData.Length <= MaxEscapedUrlLength ? withoutData : null;
    }

    private static int ResolveInitialSampleCap(
        StructuredFormVersion version,
        IReadOnlyDictionary<Guid, IReadOnlyList<StructuredSampleOption>>? samples)
    {
        if (samples is null || samples.Count == 0) return 0;

        var max = 0;
        foreach (var question in version.Questions)
        {
            if (question.CatalogId is not null && samples.TryGetValue(question.FieldId, out var list) && list.Count > max)
            {
                max = list.Count;
            }
        }

        return Math.Min(max, MaxSampleOptionsPerQuestion);
    }

    private static Dictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>> BuildCappedRuntimeOptions(
        StructuredFormVersion version,
        IReadOnlyDictionary<Guid, IReadOnlyList<StructuredSampleOption>>? samples,
        int cap)
    {
        var result = new Dictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>();
        if (samples is null || cap <= 0) return result;

        foreach (var question in version.Questions)
        {
            if (question.CatalogId is null || !samples.TryGetValue(question.FieldId, out var list) || list.Count == 0) continue;

            var take = Math.Min(list.Count, cap);
            var items = new List<WhatsAppFlowRuntimeOption>(take);
            for (var index = 0; index < take; index++)
            {
                var sample = list[index];
                items.Add(new WhatsAppFlowRuntimeOption(
                    $"o{VersionWireFormatter.Format(index + 1)}",
                    sample.Text,
                    string.IsNullOrWhiteSpace(sample.Detail) ? null : sample.Detail,
                    sample.ItemId));
            }

            result[question.FieldId] = items;
        }

        return result;
    }

    private static string BuildPayloadJson(JsonObject? runtimeData)
    {
        var payload = new JsonObject
        {
            ["screen"] = WhatsAppFlowLimits.ScreenId,
        };
        if (runtimeData is { Count: > 0 })
        {
            payload["data"] = runtimeData;
        }

        // §6.5 y §14 lección 7: Meta decodifica flow_action_payload dos veces; cada % va como \u0025 en ese JSON.
        return payload.ToJsonString(CompactJson).Replace("%", @"\u0025", StringComparison.Ordinal);
    }

    private static string FormatUrl(string basePrefix, IReadOnlyList<string> preservedQuery, string payloadJson)
    {
        var builder = new StringBuilder(basePrefix.Length + payloadJson.Length + 96);
        builder.Append(basePrefix);
        foreach (var pair in preservedQuery)
        {
            builder.Append(pair).Append('&');
        }

        builder.Append("interactive=true&flow_action=navigate&flow_action_payload=");
        builder.Append(Uri.EscapeDataString(payloadJson));
        return builder.ToString();
    }

    private static List<string> ExtractPreservedQueryPairs(string rawQuery)
    {
        var preserved = new List<string>();
        var trimmed = rawQuery.TrimStart('?');
        if (trimmed.Length == 0) return preserved;

        foreach (var segment in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = segment.IndexOf('=', StringComparison.Ordinal);
            var key = eq < 0 ? segment : segment[..eq];
            var decodedKey = Uri.UnescapeDataString(key);
            if (IsManagedOrForbiddenQueryKey(decodedKey)) continue;
            preserved.Add(segment);
        }

        return preserved;
    }

    private static bool IsManagedOrForbiddenQueryKey(string key) =>
        string.Equals(key, "interactive", StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, "flow_action", StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, "flow_action_payload", StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, "debug", StringComparison.OrdinalIgnoreCase);

    private static StructuredFormVersion? ReconstructVersionFromFieldMap(string? fieldMapJson)
    {
        if (string.IsNullOrWhiteSpace(fieldMapJson)) return null;

        try
        {
            var map = JsonSerializer.Deserialize<WhatsAppFlowFieldMap>(fieldMapJson, CompactJson);
            if (map?.Fields is null) return null;

            var questions = map.Fields.Select(field => new StructuredFormQuestion(
                field.FieldId,
                field.Type,
                Label: "Field",
                Help: field.HasCustomHelp ? "Custom" : null,
                field.Required,
                field.MaxLength,
                field.Decimals,
                field.MinSelections,
                field.MaxSelections,
                field.CatalogId,
                Presentation: null,
                Options: field.Options is null
                    ? []
                    : [.. field.Options.Select(pair => new StructuredQuestionChoice(
                        Guid.TryParse(pair.Key, out var id) ? id : Guid.Empty, pair.Value))])).ToArray();

            return new StructuredFormVersion(
                Guid.Empty,
                Guid.Empty,
                Number: 1,
                Prefix: "FRM",
                Name: "Form",
                StructuredFormAudience.Both,
                SubmitLabel: "Submit",
                questions,
                Titles: [],
                ContentHash: new string('0', WhatsAppFlowLimits.ContentHashLength));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
