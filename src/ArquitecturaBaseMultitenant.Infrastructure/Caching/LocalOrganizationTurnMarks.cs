namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// Las marcas de turno de esta copia: sin Redis configurado (el exportador OpenAPI y los proveedores técnicos) la marca es de
/// la copia (ADR 0058). Vence sola con el reloj y muere con el proceso.
/// </summary>
internal sealed class LocalOrganizationTurnMarks(TimeProvider clock) : IOrganizationTurnMarks
{
    private readonly Dictionary<string, (Guid TurnId, DateTimeOffset DueAt, DateTimeOffset ExpiresAt)> _marks = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public Task<bool> TryHoldAsync(string key, Guid turnId, DateTimeOffset dueAt, bool replaceLater, TimeSpan expiry,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            if (_marks.TryGetValue(key, out var mark) && mark.ExpiresAt > now && mark.TurnId != turnId
                && (!replaceLater || mark.DueAt <= dueAt))
                return Task.FromResult(false);
            _marks[key] = (turnId, dueAt, now + expiry);
            return Task.FromResult(true);
        }
    }

    public Task ReleaseAsync(string key, Guid turnId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (_gate)
        {
            if (_marks.TryGetValue(key, out var mark) && mark.TurnId == turnId) _marks.Remove(key);
        }

        return Task.CompletedTask;
    }
}
