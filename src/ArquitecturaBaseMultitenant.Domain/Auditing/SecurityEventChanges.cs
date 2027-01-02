using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Auditing;

/// <summary>Diff de valores técnicos; no acepta texto libre ni identificadores personales.</summary>
public sealed class SecurityEventChanges
{
    private readonly Dictionary<string, object> changes = [];

    public void AddBoolean(string key, bool? before, bool? after) => Add(key, before, after);
    public void AddCount(string key, int? before, int? after) => Add(key, before, after);
    public void AddEnum<T>(string key, T before, T after) where T : struct, Enum =>
        AddEnum<T>(key, before, (T?)after);
    public void AddEnum<T>(string key, T? before, T? after) where T : struct, Enum =>
        Add(key, before?.ToString(), after?.ToString());

    public void AddTime(string key, TimeOnly? before, TimeOnly? after) => Add(key, before, after);

    /// <summary>Un código cerrado del sistema, como una zona horaria o una hora. Un texto con espacios no entra.</summary>
    public void AddCode(string key, string? before, string? after)
    {
        if (!IsCode(before) || !IsCode(after)) throw new ArgumentException("Only technical codes are allowed.");
        Add(key, before, after);
    }

    private static bool IsCode(string? value) =>
        value is null || (value.Length is > 0 and <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || "._-+/:,".Contains(c, StringComparison.Ordinal)));

    public void AddMoney(string key, Money? before, Money? after) =>
        Add(key, before is null ? null : new { amount = before.Amount, currency = before.Currency.Value },
            after is null ? null : new { amount = after.Amount, currency = after.Currency.Value });

    public void AddUtc(string key, DateTime? before, DateTime? after)
    {
        if (before is { Kind: not DateTimeKind.Utc } || after is { Kind: not DateTimeKind.Utc })
            throw new ArgumentException("Change instants must be UTC.");
        Add(key, before, after);
    }

    /// <summary>El registro técnico sobre el que se actuó, cuando el evento no tiene una columna para él (por ejemplo, una plantilla).</summary>
    public void AddSubject(string key, Guid id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (id == Guid.Empty) throw new ArgumentException("The subject id cannot be empty.", nameof(id));
        changes.Add(key, new { id });
    }

    public string ToJson() => JsonSerializer.Serialize(changes);

    private void Add<T>(string key, T before, T after)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (!EqualityComparer<T>.Default.Equals(before, after)) changes.Add(key, new { before, after });
    }
}
