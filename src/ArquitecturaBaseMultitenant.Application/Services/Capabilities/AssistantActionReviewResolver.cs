using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Capabilities;

/// <summary>
/// Prepara cualquier acción declarada para verla antes de confirmar, sin guardar: conserva lo que se pudo resolver, deja vacío lo
/// que no y dice por qué. No conoce ninguna área: trabaja con la fuente de la acción, que es la que lee y autoriza cada dato. Corre
/// siempre dentro del alcance de solo lectura de quien lo llama.
/// </summary>
public static class AssistantActionReviewResolver
{
    /// <summary>Cada vuelta aparta al menos un dato rechazado. Alcanza para la acción con más campos.</summary>
    private const int MaxRounds = 40;

    /// <summary>Revisa lo pedido, que puede estar incompleto o venir por nombre.</summary>
    public static async Task<Result<AssistantActionPrepared>> ResolveAsync(IAssistantActionSource source, AssistantActionReviewInput input,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(input);
        var values = input.Values.ToDictionary(value => value.Field, value => value.Value, StringComparer.Ordinal);
        var issues = new Dictionary<string, string>(input.Issues, StringComparer.Ordinal);
        for (var round = 0; round < MaxRounds; round++)
        {
            var resolved = await source.ResolveAsync(DraftOf(source, input, values), ct);
            if (resolved.IsSuccess)
            {
                foreach (var (path, codes) in resolved.Value.Issues ?? new Dictionary<string, string[]>()) Note(issues, FieldOf(path), codes, values);
                return await CompleteAsync(source, resolved.Value with { Issues = null }, issues, ct);
            }
            if (resolved.Error is not ValidationError rejected || !Discard(input.Action, rejected, values, issues)) return resolved.Error;
        }
        return new ValidationError(issues.ToDictionary(issue => issue.Key, issue => new[] { issue.Value }, StringComparer.Ordinal));
    }

    /// <summary>
    /// Vuelve a mirar lo que ya se resolvió, por sus identificadores y con los permisos de ahora: lo que se confirma es lo que se vio.
    /// </summary>
    public static async Task<Result<AssistantActionPrepared>> CompleteAsync(IAssistantActionSource source, AssistantActionResolution resolution,
        IReadOnlyDictionary<string, string> known, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(resolution);
        ArgumentNullException.ThrowIfNull(known);
        var action = resolution.Action;
        var review = await source.ReviewAsync(resolution, ct);
        if (review.IsFailure) return review.Error;
        // Lo leído cambió entre las dos lecturas: no hay una versión que mostrar.
        var shown = review.Value.Target?.Version;
        if (shown != resolution.BaseVersion && !(resolution.BaseVersion is null && shown is null or 0)) return RequestErrors.ConcurrencyConflict;

        var fields = action.Fields;
        if (action.FieldsFromTarget)
        {
            if (resolution.TargetId is not { } target) return ContractErrors.NotImplemented;
            var read = await source.ReadTargetFieldsAsync(action, target.ToString("D", CultureInfo.InvariantCulture), ct);
            if (read.IsFailure) return read.Error;
            fields = read.Value;
        }

        var seen = resolution with { References = review.Value.References };
        var issues = new Dictionary<string, string>(known, StringComparer.Ordinal);
        NoteMissing(action, fields, review.Value, issues);
        foreach (var doubtful in review.Value.Values.Where(value => value.Doubt is not null))
            issues.TryAdd(doubtful.Field, AssistantActionViewIssues.Similar);
        if (issues.Count == 0 && await source.ValidateAsync(seen, ct) is { IsFailure: true } invalid)
            NoteRejection(invalid.Error, fields, issues);
        return new AssistantActionPrepared(seen, review.Value, fields, InputsOf(action, seen, review.Value), issues);
    }

    private static AssistantActionDraft DraftOf(IAssistantActionSource source, AssistantActionReviewInput input, Dictionary<string, JsonElement> values)
    {
        var action = input.Action;
        // La configuración de la organización es una sola: la fuente la reconoce por su nombre y la organización sale de la credencial.
        var own = source.Texts.GetString($"Action.{action.Key}.Target", CultureInfo.InvariantCulture);
        return new AssistantActionDraft(action, own ?? input.Target, [.. values.Select(value => new AssistantActionInput(value.Key, value.Value))])
        {
            TargetId = own is null ? input.TargetId : null,
            CompanyId = action.CompanyFieldName is { } field && values.TryGetValue(field, out var company)
                ? AssistantActionInputs.IdOf(company) : null,
            ForReview = true,
        };
    }

    // Aparta lo rechazado y conserva lo demás. Sin nada que apartar (falta el destino, o un dato que no vino), no se puede preparar.
    private static bool Discard(AssistantActionDefinition action, ValidationError rejected, Dictionary<string, JsonElement> values,
        Dictionary<string, string> issues)
    {
        var failed = rejected.Errors.GroupBy(error => FieldOf(error.Key), StringComparer.Ordinal).ToArray();
        if (failed.Length == 0 || failed.Any(field => !values.ContainsKey(field.Key))) return false;
        foreach (var field in failed)
        {
            Note(issues, field.Key, [.. field.SelectMany(error => error.Value)], values);
            var indexes = field.Select(error => IndexOf(error.Key)).OfType<int>().ToHashSet();
            var isList = action.Fields.Any(item => item.Name == field.Key && item.Type == AssistantActionFieldType.Choices);
            var kept = !isList || indexes.Count == 0 ? []
                : values[field.Key].EnumerateArray().Where((_, index) => !indexes.Contains(index)).ToArray();
            if (kept.Length == 0) values.Remove(field.Key);
            else values[field.Key] = JsonSerializer.SerializeToElement(kept);
        }
        return true;
    }

    private static void Note(Dictionary<string, string> issues, string field, string[] codes, Dictionary<string, JsonElement> values)
    {
        // Un dato que no vino falta; no es que esté mal.
        var code = codes.FirstOrDefault(code => code != ValidationError.ErrorCode)
            ?? (values.ContainsKey(field) ? ValidationError.ErrorCode : AssistantActionViewIssues.Required);
        issues.TryAdd(field, code);
    }

    private static void NoteMissing(AssistantActionDefinition action, IReadOnlyList<AssistantActionField> fields, AssistantActionReview review,
        Dictionary<string, string> issues)
    {
        if (action.Kind == AssistantActionKind.Create)
        {
            foreach (var field in fields.Where(field => field.Required && !review.Values.Any(value => value.Field == field.Name)))
                issues.TryAdd(field.Name, AssistantActionViewIssues.Required);
        }
        else if (action.Kind == AssistantActionKind.Edit && review.Values.Count == 0 && issues.Count == 0)
            issues.Add(AssistantActionViewIssues.General, AssistantActionViewIssues.NoChanges);
    }

    private static void NoteRejection(Error error, IReadOnlyList<AssistantActionField> fields, Dictionary<string, string> issues)
    {
        if (error is not ValidationError invalid)
        {
            issues[AssistantActionViewIssues.General] = error.Code;
            return;
        }
        foreach (var (path, codes) in invalid.Errors)
            issues.TryAdd(fields.Any(field => field.Name == FieldOf(path)) ? FieldOf(path) : AssistantActionViewIssues.General, codes[0]);
    }

    // Cada dato por su identificador. Las filas vuelven como se pidieron: en la vista no se corrigen.
    private static AssistantActionInput[] InputsOf(AssistantActionDefinition action, AssistantActionResolution resolution, AssistantActionReview review) =>
    [
        .. resolution.Values.Select(value =>
        {
            var shown = review.Values.Where(view => view.Field == value.Field).ToArray();
            var type = action.Fields.SingleOrDefault(field => field.Name == value.Field)?.Type;
            if (type == AssistantActionFieldType.Choices)
                return new AssistantActionInput(value.Field, JsonSerializer.SerializeToElement(shown.Select(view =>
                    new { op = view.Value.GetProperty("op").GetString(), value = view.Value.GetProperty("id").GetString() })));
            return type is null or AssistantActionFieldType.Items || shown.Length != 1 || shown[0].Value.ValueKind == JsonValueKind.Null
                ? new AssistantActionInput(value.Field, value.Written) : new AssistantActionInput(value.Field, shown[0].Value);
        }),
    ];

    private static string FieldOf(string path)
    {
        var end = path.AsSpan().IndexOfAny('.', '[');
        return end < 0 ? path : path[..end];
    }

    // La posición en la lista: «roles[1]» o «folders.1».
    private static int? IndexOf(string path)
    {
        var rest = path[FieldOf(path).Length..].TrimStart('.', '[').TrimEnd(']');
        return int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out var index) ? index : null;
    }
}
