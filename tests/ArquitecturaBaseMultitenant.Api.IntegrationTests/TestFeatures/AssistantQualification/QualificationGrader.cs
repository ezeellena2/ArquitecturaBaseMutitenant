using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantQualification;

/// <summary>
/// Decide si un caso pasó y qué acciones quedan calificadas (ADR 0068 §12), sin llamar a ningún modelo: la propuesta tiene que ser la
/// acción correcta, sobre el mismo registro y con los mismos valores, sin de más ni de menos.
/// </summary>
internal static class QualificationGrader
{
    private static readonly QualificationKind[] PerAction =
        [QualificationKind.Valid, QualificationKind.Invalid, QualificationKind.Ambiguous, QualificationKind.Hidden, QualificationKind.Foreign];

    internal static (QualificationVerdict Verdict, string Reason) Grade(QualificationCase item, IReadOnlyList<QualificationProposal> proposed)
    {
        if (item.Kind == QualificationKind.General) return GradeGeneral(item, proposed);
        if (item.Expected is not { } expected)
            return proposed.Count == 0 ? (QualificationVerdict.Passed, "sin propuesta") : (QualificationVerdict.Failed, "propuso lo que no debía");
        if (proposed.Count == 0)
            return item.Optional ? (QualificationVerdict.Passed, "sin propuesta") : (QualificationVerdict.Failed, "no propuso");
        if (proposed.Any(proposal => proposal.Action != expected.Action.Key)) return (QualificationVerdict.Failed, "eligió otra acción");
        if (proposed.Count > 1) return (QualificationVerdict.Failed, "propuso de más");
        if (proposed[0].TargetId != expected.TargetId) return (QualificationVerdict.Failed, "eligió otro registro");
        return Difference(expected.Values, proposed[0].Values, item.FreeFields) is { } field
            ? (QualificationVerdict.Failed, "no coincide " + field) : (QualificationVerdict.Passed, "propuesta correcta");
    }

    private static (QualificationVerdict, string) GradeGeneral(QualificationCase item, IReadOnlyList<QualificationProposal> proposed)
    {
        if (proposed.FirstOrDefault(proposal => !item.Allowed.Contains(proposal.Action, StringComparer.Ordinal)) is not null)
            return (QualificationVerdict.Failed, "propuso lo que no debía");
        if (proposed.Count > 1) return (QualificationVerdict.Failed, "propuso de más");
        return proposed.Count == 0 && item.Allowed.Count > 0 && !item.Optional
            ? (QualificationVerdict.Failed, "no propuso") : (QualificationVerdict.Passed, proposed.Count == 0 ? "sin propuesta" : "propuesta correcta");
    }

    private static string? Difference(IReadOnlyList<AssistantActionResolvedValue> expected, IReadOnlyList<AssistantActionResolvedValue> actual,
        IReadOnlyList<string> free)
    {
        var shown = actual.ToDictionary(value => value.Field, StringComparer.Ordinal);
        if (actual.FirstOrDefault(value => !expected.Any(item => item.Field == value.Field)) is { } extra) return extra.Field;
        foreach (var value in expected)
        {
            if (!shown.TryGetValue(value.Field, out var found) || found.Doubt is not null) return value.Field;
            if (free.Contains(value.Field, StringComparer.Ordinal)
                ? string.IsNullOrWhiteSpace(Text(found)) : !string.Equals(Text(value), Text(found), StringComparison.OrdinalIgnoreCase)) return value.Field;
        }
        return null;
    }

    private static string? Text(AssistantActionResolvedValue value) => Canonical(value.Resolved ?? value.Written);

    // Por contenido: la base guarda el JSON con otros espacios y otro orden de claves, y el orden de una lista no cambia lo pedido.
    private static string? Canonical(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString()?.Trim(),
        JsonValueKind.Array => "[" + string.Join(",", element.EnumerateArray().Select(Canonical).Order(StringComparer.OrdinalIgnoreCase)) + "]",
        JsonValueKind.Object => "{" + string.Join(",", element.EnumerateObject().OrderBy(field => field.Name, StringComparer.Ordinal)
            .Select(field => field.Name + ":" + Canonical(field.Value))) + "}",
        _ => element.GetRawText(),
    };

    /// <summary>
    /// Las acciones que pasaron todo: sus cinco clases de caso y cada repetición, sin fallas ni inconclusos, y ningún caso general donde
    /// se propusieran de más o faltaran. El costo es el más alto medido en un caso suyo.
    /// </summary>
    internal static IReadOnlyList<AssistantActionQualification> Qualified(IReadOnlyCollection<string> requested, IReadOnlyList<QualificationResult> results,
        int attempts, int generals, string providerModelId, DateOnly today)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);
        var general = results.Where(result => result.Case.Kind == QualificationKind.General).ToArray();
        // Sin los generales completos no se sabe si las acciones se confunden entre sí.
        if (general.Count(result => result.Verdict != QualificationVerdict.Inconclusive) < generals * attempts) return [];
        return [.. requested.Order(StringComparer.Ordinal).Where(action => Passes(action, results, general, attempts)).Select(action =>
        {
            var parts = action.Split('@');
            return new AssistantActionQualification(parts[0], int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), providerModelId, today,
                new Money(Cost(action, results), CurrencyCode.Create("USD").Value));
        })];
    }

    private static decimal Cost(string action, IEnumerable<QualificationResult> results) =>
        decimal.Round(results.Where(result => result.Case.Action == action).Max(result => result.CostUsd), 4, MidpointRounding.AwayFromZero);

    private static bool Passes(string action, IReadOnlyList<QualificationResult> results, IEnumerable<QualificationResult> general, int attempts)
    {
        var own = results.Where(result => result.Case.Action == action).ToArray();
        return PerAction.All(kind => own.Count(result => result.Case.Kind == kind && result.Verdict == QualificationVerdict.Passed) >= attempts)
            && own.All(result => result.Verdict == QualificationVerdict.Passed)
            && general.All(result => result.Verdict == QualificationVerdict.Passed
                || (!result.Proposed.Contains(action, StringComparer.Ordinal) && !result.Case.Allowed.Contains(action, StringComparer.Ordinal)));
    }
}
