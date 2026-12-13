using System.Text;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Proyecta sólo los campos buscables autorizados por el contrato de la bandeja.</summary>
internal static partial class FormDocumentSearchTextBuilder
{
    private const int MaximumCharacters = 4096;

    internal static string? FromClassification(string? name, StructuredDocumentClassification classification) =>
        Build(name, classification.SearchValues);

    internal static string? FromExtraction(string? previous, FormReading reading, IReadOnlyList<FormDocumentCheckedValue> values)
    {
        var rules = reading.Fields.ToDictionary(field => field.FieldId);
        var observed = values.Where(field => field is { Status: not FormFixedValidationStatus.Unread, Value: not null })
            .Select(field => ForRule(field, rules.GetValueOrDefault(field.FieldId), reading.DuplicateFieldIds.Contains(field.FieldId)))
            .OfType<StructuredDocumentSearchValue>();
        return Build(previous, observed);
    }

    private static StructuredDocumentSearchValue? ForRule(FormDocumentCheckedValue field, FormReadingField? rule, bool identifiesOperation)
    {
        var value = FormDocumentValuePolicy.Canonical(field.Value!);
        if (value is null || rule is null) return null;
        if (rule.Validations.Contains(FormFixedValidation.Amount)) return new(StructuredDocumentSearchKind.Amount, value);
        if (rule.Validations.Contains(FormFixedValidation.TaxId)) return new(StructuredDocumentSearchKind.TaxId, value);
        return identifiesOperation && field.Value!.Text is not null ? new(StructuredDocumentSearchKind.Operation, value) : null;
    }

    private static string? Build(string? existing, IEnumerable<StructuredDocumentSearchValue> values)
    {
        var aliases = values.SelectMany(ToAliases).Distinct(StringComparer.OrdinalIgnoreCase).Take(80);
        return TextNormalizer.Truncate(TextNormalizer.Clean(string.Join(' ', new[] { existing ?? string.Empty }.Concat(aliases))), MaximumCharacters);
    }

    private static IEnumerable<string> ToAliases(StructuredDocumentSearchValue entry)
    {
        var value = entry.Value.Trim();
        switch (entry.Kind)
        {
            case StructuredDocumentSearchKind.Amount when FormCatalogValueText.TryParseNumber(value, false, out var amount):
                var canonical = FormCatalogValueText.Number(amount);
                yield return canonical;
                yield return canonical.Replace('.', ',');
                yield return GroupThousands(canonical);
                break;
            case StructuredDocumentSearchKind.TaxId when FormFixedValidationPolicy.Evaluate(FormFixedValidation.TaxId, value) != FormFixedValidationStatus.Unread:
                var digits = value.Replace("-", "", StringComparison.Ordinal);
                yield return digits;
                yield return $"{digits[..2]}-{digits[2..10]}-{digits[10..]}";
                break;
            case StructuredDocumentSearchKind.Operation when OperationShape().IsMatch(value):
                yield return value;
                break;
        }
    }

    private static string GroupThousands(string canonical)
    {
        var point = canonical.IndexOf('.', StringComparison.Ordinal);
        var integer = point < 0 ? canonical : canonical[..point];
        var sign = integer.StartsWith('-') ? 1 : 0;
        var grouped = new StringBuilder(canonical.Length + 8);
        for (var index = 0; index < integer.Length; index++)
        {
            if (index > sign && (integer.Length - index) % 3 == 0) grouped.Append('.');
            grouped.Append(integer[index]);
        }
        if (point >= 0) grouped.Append(',').Append(canonical.AsSpan(point + 1));
        return grouped.ToString();
    }

    [GeneratedRegex(@"\A[a-zA-Z0-9][a-zA-Z0-9./_\-]{0,47}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex OperationShape();
}
