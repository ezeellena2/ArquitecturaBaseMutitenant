using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Los ajustes personales del tablero de respuestas de un formulario para una cuenta dentro de la organización (E15, §Datos):
/// sin <c>IVersioned</c> ni auditoría porque pertenece a una sola persona, y sin FK a <c>identity.AspNetUsers</c> porque la cuenta
/// es global (la baja de cuenta los borra con <c>FormsAccountDeletionParticipant</c>).
/// </summary>
public sealed class FormDashboardSettings : ITenantOwned
{
    /// <summary>Claves máximas combinadas entre <c>hiddenCards</c> y <c>countBy</c> (E15, §Contrato).</summary>
    public const int MaxKeys = 100;

    /// <summary>Lo que cuenta una tarjeta por omisión: la cantidad de respuestas.</summary>
    public const string CountMetric = "count";

    /// <summary>Una tarjeta que suma una pregunta de número: <c>sum:&lt;fieldId&gt;</c>.</summary>
    public const string SumMetricPrefix = "sum:";

    private const string HiddenCardsField = "hiddenCards";
    private const string CountByField = "countBy";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private FormDashboardSettings() { }

    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public string Settings { get; private set; } = """{"hiddenCards":[],"countBy":{}}""";
    public DateTime UpdatedAtUtc { get; private set; }

    public static Result<FormDashboardSettings> Create(
        Guid userId,
        Guid definitionId,
        IReadOnlyList<string> hiddenCards,
        IReadOnlyDictionary<string, string> countBy,
        DateTime updatedAtUtc)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user is required.", nameof(userId));
        if (definitionId == Guid.Empty) throw new ArgumentException("A definition id is required.", nameof(definitionId));
        if (updatedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(updatedAtUtc));

        var normalized = NormalizeSettings(hiddenCards, countBy);
        if (normalized.IsFailure) return Result.Failure<FormDashboardSettings>(normalized.Error);

        return new FormDashboardSettings
        {
            UserId = userId,
            DefinitionId = definitionId,
            Settings = normalized.Value,
            UpdatedAtUtc = updatedAtUtc,
        };
    }

    public Result Replace(
        IReadOnlyList<string> hiddenCards,
        IReadOnlyDictionary<string, string> countBy,
        DateTime updatedAtUtc)
    {
        if (updatedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(updatedAtUtc));

        var normalized = NormalizeSettings(hiddenCards, countBy);
        if (normalized.IsFailure) return normalized.Error;

        Settings = normalized.Value;
        UpdatedAtUtc = updatedAtUtc;
        return Result.Success();
    }

    public FormDashboardSettingsData ReadSettings() => Read(Settings);

    /// <summary>
    /// Los ajustes guardados en <see cref="Settings"/>, sin lo que no tiene forma de clave o de métrica: lo usa el <c>GET</c>, que lee
    /// el JSON sin cargar la entidad.
    /// </summary>
    public static FormDashboardSettingsData Read(string? settings)
    {
        if (string.IsNullOrWhiteSpace(settings))
        {
            return new FormDashboardSettingsData([], new Dictionary<string, string>(StringComparer.Ordinal));
        }

        var parsed = JsonSerializer.Deserialize<StoredSettings>(settings, JsonOptions);
        var hidden = parsed?.HiddenCards?.Where(IsValidCardKey).Distinct(StringComparer.Ordinal).ToArray() ?? [];
        var countBy = new Dictionary<string, string>(StringComparer.Ordinal);
        if (parsed?.CountBy is not null)
        {
            foreach (var (key, value) in parsed.CountBy)
            {
                if (IsValidCardKey(key) && TryNormalizeMetric(value, out var metric))
                {
                    countBy[key] = metric;
                }
            }
        }

        return new FormDashboardSettingsData(hidden, countBy);
    }

    private static Result<string> NormalizeSettings(
        IReadOnlyList<string>? hiddenCards,
        IReadOnlyDictionary<string, string>? countBy)
    {
        if (hiddenCards is null || hiddenCards.Count > MaxKeys)
        {
            return FormDashboardErrors.SettingsInvalid(HiddenCardsField);
        }

        if (countBy is null || countBy.Count > MaxKeys)
        {
            return FormDashboardErrors.SettingsInvalid(CountByField);
        }

        var normalizedHidden = new List<string>(hiddenCards.Count);
        var seenHidden = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rawCard in hiddenCards)
        {
            if (string.IsNullOrWhiteSpace(rawCard))
            {
                return FormDashboardErrors.SettingsInvalid(HiddenCardsField);
            }

            var trimmed = rawCard.Trim();
            if (!IsValidCardKey(trimmed))
            {
                return FormDashboardErrors.SettingsInvalid(HiddenCardsField);
            }

            if (seenHidden.Add(trimmed))
            {
                normalizedHidden.Add(trimmed);
            }
        }

        var normalizedCountBy = new Dictionary<string, string>(countBy.Count, StringComparer.Ordinal);
        foreach (var (rawKey, rawMetric) in countBy)
        {
            if (string.IsNullOrWhiteSpace(rawKey))
            {
                return FormDashboardErrors.SettingsInvalid(CountByField);
            }

            var trimmedKey = rawKey.Trim();
            if (!IsValidCardKey(trimmedKey)
                || !TryNormalizeMetric(rawMetric, out var normalizedMetric)
                || !normalizedCountBy.TryAdd(trimmedKey, normalizedMetric))
            {
                return FormDashboardErrors.SettingsInvalid(CountByField);
            }
        }

        if (normalizedHidden.Count + normalizedCountBy.Count > MaxKeys)
        {
            return FormDashboardErrors.SettingsInvalid(normalizedCountBy.Count > 0 ? CountByField : HiddenCardsField);
        }

        return JsonSerializer.Serialize(new StoredSettings(normalizedHidden, normalizedCountBy), JsonOptions);
    }

    private static bool IsValidCardKey(string? key) =>
        key is { Length: > 0 and <= TextLimits.ShortName } && !key.Any(char.IsControl);

    private static bool TryNormalizeMetric(string? rawMetric, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawMetric)) return false;

        var trimmed = rawMetric.Trim();
        if (string.Equals(trimmed, CountMetric, StringComparison.Ordinal))
        {
            normalized = CountMetric;
            return true;
        }

        if (trimmed.StartsWith(SumMetricPrefix, StringComparison.Ordinal)
            && Guid.TryParse(trimmed.AsSpan(SumMetricPrefix.Length), out var fieldId)
            && fieldId != Guid.Empty)
        {
            normalized = $"{SumMetricPrefix}{fieldId:D}";
            return true;
        }

        return false;
    }

    private sealed record StoredSettings(List<string>? HiddenCards, Dictionary<string, string>? CountBy);
}

/// <summary>Proyección tipada de <see cref="FormDashboardSettings.Settings"/> (<c>hiddenCards</c> y <c>countBy</c>).</summary>
public sealed record FormDashboardSettingsData(
    IReadOnlyList<string> HiddenCards,
    IReadOnlyDictionary<string, string> CountBy)
{
    public override string ToString() => nameof(FormDashboardSettingsData);
}
